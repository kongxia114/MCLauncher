Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

Public Class UpdateInfo
    Public Property Version As Version
    Public Property TagName As String = ""
    Public Property ReleaseUrl As String = ""
    Public Property AssetName As String = ""
    Public Property AssetUrl As String = ""
    Public Property AssetSize As Long
    Public Property ReleaseNotes As String = ""
    ''' <summary>更新信息来源：github / php。</summary>
    Public Property Source As String = "github"
    ''' <summary>GitHub 不可用，版本信息来自站点备用源时不再自动下载。</summary>
    Public Property FromFallback As Boolean
End Class

Public Class UpdateDownloadProgress
    Public Property BytesReceived As Long
    Public Property TotalBytes As Long
    Public Property BytesPerSecond As Double
End Class

''' <summary>GitHub Release 自动更新：检查、下载和退出后替换安装。</summary>
Public NotInheritable Class UpdateService
    Private Const UserAgentValue As String = "MCLauncher-Updater/5"
    Private Shared ReadOnly ProxyPrefixes As String() = {
        "https://ghproxy.net/",
        "https://gh-proxy.com/"
    }

    Private Shared ReadOnly ApiClient As HttpClient = CreateClient(TimeSpan.FromSeconds(10))
    Private Shared ReadOnly DownloadClient As HttpClient = CreateClient(Timeout.InfiniteTimeSpan)

    Private Sub New()
    End Sub

    Public Shared ReadOnly Property ProxyDisplayName As String
        Get
            Return "ghproxy.net"
        End Get
    End Property

    ''' <summary>下载和安装的临时工作目录。系统临时目录不可写时回退到程序目录。</summary>
    Public Shared Function CreateUpdateWorkDirectory() As String
        Dim custom As String = Environment.GetEnvironmentVariable("MCL_UPDATE_TEMP")
        Dim candidates As New List(Of String)()
        If Not String.IsNullOrWhiteSpace(custom) Then candidates.Add(custom)
        candidates.Add(Path.Combine(Path.GetTempPath(), "MCLauncherUpdate"))
        candidates.Add(Path.Combine(AppContext.BaseDirectory, ".update-temp"))

        For Each root In candidates
            Try
                Dim folder As String = Path.Combine(root, Guid.NewGuid().ToString("N"))
                Directory.CreateDirectory(folder)
                Return folder
            Catch
            End Try
        Next
        Throw New InvalidOperationException("无法创建自动更新临时目录。")
    End Function

    ''' <summary>检查失败（断网、限流、无 Release）时返回 Nothing，由调用方静默跳过。</summary>
    Public Shared Async Function CheckForUpdateAsync() As Task(Of UpdateInfo)
        ' 优先 GitHub Release；GitHub 请求失败、超时、限流或无可用 Release 时
        ' 才使用站点 JSON 备用源。GitHub 正常但没有新版本时不再查询站点。
        ' 测试时可用 MCL_UPDATE_SOURCE=php / github 只测试其中一个来源。
        Dim requestedSource As String = If(Environment.GetEnvironmentVariable("MCL_UPDATE_SOURCE"), "").Trim()
        Dim useGitHub As Boolean = Not String.Equals(requestedSource, "php", StringComparison.OrdinalIgnoreCase)
        Dim allowPhpFallback As Boolean = Not String.Equals(requestedSource, "github", StringComparison.OrdinalIgnoreCase)
        Dim currentVersion As Version = NormalizeVersion(BuildInfo.CurrentVersion)

        If useGitHub Then
            Dim githubResult As GitHubFetchResult = Await FetchGitHubUpdateAsync()
            If githubResult.Succeeded Then
                If githubResult.Update IsNot Nothing AndAlso githubResult.Update.Version > currentVersion Then
                    githubResult.Update.Source = "github"
                    githubResult.Update.FromFallback = False
                    Return githubResult.Update
                End If
                ' GitHub 正常返回但没有新版本：不再检查站点。
                Return Nothing
            End If
        End If

        If allowPhpFallback Then
            Dim phpUpdate As UpdateInfo = Await FetchPhpUpdateAsync()
            If phpUpdate IsNot Nothing AndAlso phpUpdate.Version > currentVersion Then
                phpUpdate.Source = "php"
                phpUpdate.FromFallback = True
                Return phpUpdate
            End If
        End If
        Return Nothing
    End Function

    Private Class GitHubFetchResult
        Public Property Succeeded As Boolean
        Public Property Update As UpdateInfo
    End Class

    Private Shared Async Function FetchGitHubUpdateAsync() As Task(Of GitHubFetchResult)
        Try
            Using cancellation As New CancellationTokenSource(TimeSpan.FromSeconds(10))
                Using request As New HttpRequestMessage(HttpMethod.Get, BuildInfo.LatestReleaseApiUrl)
                    request.Headers.Accept.ParseAdd("application/vnd.github+json")
                    Using response As HttpResponseMessage = Await ApiClient.SendAsync(
                        request, HttpCompletionOption.ResponseContentRead, cancellation.Token)
                        If Not response.IsSuccessStatusCode Then Return New GitHubFetchResult With {.Succeeded = False}
                        Dim json As String = Await response.Content.ReadAsStringAsync(cancellation.Token)
                        Dim parsed As UpdateInfo = ParseLatestRelease(json)
                        If parsed Is Nothing Then Return New GitHubFetchResult With {.Succeeded = False}
                        Return New GitHubFetchResult With {.Succeeded = True, .Update = parsed}
                    End Using
                End Using
            End Using
        Catch
            Return New GitHubFetchResult With {.Succeeded = False}
        End Try
    End Function

    Private Shared Async Function FetchPhpUpdateAsync() As Task(Of UpdateInfo)
        Try
            Using cancellation As New CancellationTokenSource(TimeSpan.FromSeconds(10))
                Using request As New HttpRequestMessage(HttpMethod.Get, BuildInfo.PhpUpdateApiUrl)
                    request.Headers.Accept.ParseAdd("application/json")
                    If Not String.IsNullOrWhiteSpace(BuildSecrets.PhpApiKey) Then
                        request.Headers.TryAddWithoutValidation("X-API-Key", BuildSecrets.PhpApiKey)
                    End If
                    Using response As HttpResponseMessage = Await ApiClient.SendAsync(
                        request, HttpCompletionOption.ResponseContentRead, cancellation.Token)
                        If Not response.IsSuccessStatusCode Then Return Nothing
                        Dim json As String = Await response.Content.ReadAsStringAsync(cancellation.Token)
                        Return ParsePhpUpdate(json)
                    End Using
                End Using
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    Private Shared Function ParseLatestRelease(json As String) As UpdateInfo
        Using document As JsonDocument = JsonDocument.Parse(json)
            Dim root As JsonElement = document.RootElement
            Dim tagName As String = GetString(root, "tag_name")
            Dim latestVersion As Version = ParseVersion(tagName)
            If latestVersion Is Nothing Then Return Nothing

            Dim releaseUrl As String = GetString(root, "html_url")
            Dim notes As String = GetString(root, "body")
            Dim selectedAsset As JsonElement? = Nothing
            Dim selectedName As String = ""

            Dim assetsElement As JsonElement
            If root.TryGetProperty("assets", assetsElement) AndAlso assetsElement.ValueKind = JsonValueKind.Array Then
                For Each asset In assetsElement.EnumerateArray()
                    Dim name As String = GetString(asset, "name")
                    If Not name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then Continue For
                    If name.Contains("MCLauncher", StringComparison.OrdinalIgnoreCase) OrElse
                       name.Contains("win-x64", StringComparison.OrdinalIgnoreCase) Then
                        selectedAsset = asset
                        selectedName = name
                        Exit For
                    End If
                Next
            End If
            If selectedAsset Is Nothing OrElse String.IsNullOrWhiteSpace(selectedName) Then Return Nothing

            Dim assetUrl As String = GetString(selectedAsset.Value, "browser_download_url")
            If String.IsNullOrWhiteSpace(assetUrl) Then Return Nothing
            Dim size As Long = 0
            Dim sizeElement As JsonElement
            If selectedAsset.Value.TryGetProperty("size", sizeElement) Then
                Long.TryParse(sizeElement.ToString(), size)
            End If

            Return New UpdateInfo With {
                .Version = latestVersion,
                .TagName = tagName,
                .ReleaseUrl = releaseUrl,
                .AssetName = selectedName,
                .AssetUrl = assetUrl,
                .AssetSize = size,
                .ReleaseNotes = notes,
                .Source = "github"
            }
        End Using
    End Function

    Private Shared Function ParsePhpUpdate(json As String) As UpdateInfo
        Using document As JsonDocument = JsonDocument.Parse(json)
            Dim root As JsonElement = document.RootElement
            If Not GetBool(root, "ok") Then Return Nothing

            Dim latestElement As JsonElement
            If Not root.TryGetProperty("latest", latestElement) OrElse latestElement.ValueKind <> JsonValueKind.Object Then Return Nothing

            Dim tagName As String = GetString(latestElement, "version")
            Dim latestVersion As Version = ParseVersion(tagName)
            If latestVersion Is Nothing Then Return Nothing

            Dim assetName As String = ""
            Dim assetUrl As String = ""
            Dim assetSize As Long = 0
            Dim platformsElement As JsonElement
            If latestElement.TryGetProperty("platforms", platformsElement) AndAlso platformsElement.ValueKind = JsonValueKind.Array Then
                For Each platform In platformsElement.EnumerateArray()
                    If GetString(platform, "platform") <> "windows-x64" Then Continue For
                    If Not GetBool(platform, "available") Then Continue For
                    Dim assetElement As JsonElement
                    If Not platform.TryGetProperty("asset", assetElement) OrElse assetElement.ValueKind <> JsonValueKind.Object Then Continue For
                    assetName = GetString(assetElement, "file_name")
                    assetUrl = GetString(assetElement, "url")
                    Dim sizeElement As JsonElement
                    If assetElement.TryGetProperty("size", sizeElement) Then
                        Long.TryParse(sizeElement.ToString(), assetSize)
                    End If
                    Exit For
                Next
            End If

            If String.IsNullOrWhiteSpace(assetUrl) Then Return Nothing
            If String.IsNullOrWhiteSpace(assetName) Then
                Try
                    assetName = Path.GetFileName(New Uri(assetUrl).AbsolutePath)
                Catch
                End Try
            End If
            If String.IsNullOrWhiteSpace(assetName) Then assetName = "MCLauncher-update.zip"

            Dim releaseUrl As String = BuildInfo.RepositoryUrl & "/releases/tag/" & Uri.EscapeDataString(tagName)
            Return New UpdateInfo With {
                .Version = latestVersion,
                .TagName = tagName,
                .ReleaseUrl = releaseUrl,
                .AssetName = assetName,
                .AssetUrl = assetUrl,
                .AssetSize = assetSize,
                .ReleaseNotes = GetString(latestElement, "notes"),
                .Source = "php"
            }
        End Using
    End Function

    ''' <summary>下载更新包。useProxy=True 时通过公共 GitHub 代理站重试。</summary>
    Public Shared Async Function DownloadUpdateAsync(update As UpdateInfo,
                                                     destinationFile As String,
                                                     useProxy As Boolean,
                                                     progress As IProgress(Of UpdateDownloadProgress),
                                                     cancellationToken As CancellationToken) As Task
        Dim url As String = If(useProxy, ProxyPrefixes(0) & update.AssetUrl, update.AssetUrl)
        Dim partFile As String = destinationFile & ".part"
        Directory.CreateDirectory(Path.GetDirectoryName(destinationFile))
        If File.Exists(partFile) Then File.Delete(partFile)
        If File.Exists(destinationFile) Then File.Delete(destinationFile)

        Try
            Using request As New HttpRequestMessage(HttpMethod.Get, url)
                request.Headers.Accept.ParseAdd("application/octet-stream")
                Using response As HttpResponseMessage = Await DownloadClient.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    response.EnsureSuccessStatusCode()
                    Dim total As Long = response.Content.Headers.ContentLength.GetValueOrDefault()
                    If total <= 0 Then total = update.AssetSize

                    Using input As Stream = Await response.Content.ReadAsStreamAsync(cancellationToken)
                        Using output As New FileStream(partFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                            Dim buffer(81919) As Byte
                            Dim received As Long = 0
                            Dim watch As Stopwatch = Stopwatch.StartNew()
                            Dim lastReportAt As Long = 0
                            Dim lastReportBytes As Long = 0
                            While True
                                Using readCancellation As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                                    readCancellation.CancelAfter(TimeSpan.FromSeconds(20))
                                    Dim read As Integer = Await input.ReadAsync(buffer.AsMemory(0, buffer.Length), readCancellation.Token)
                                    If read = 0 Then Exit While
                                    Await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                                    received += read

                                    Dim elapsed As Long = watch.ElapsedMilliseconds
                                    If elapsed - lastReportAt >= 180 Then
                                        Dim speed As Double = (received - lastReportBytes) * 1000.0 / Math.Max(1, elapsed - lastReportAt)
                                        progress?.Report(New UpdateDownloadProgress With {
                                            .BytesReceived = received,
                                            .TotalBytes = total,
                                            .BytesPerSecond = speed
                                        })
                                        lastReportAt = elapsed
                                        lastReportBytes = received
                                    End If
                                End Using
                            End While
                            Await output.FlushAsync(cancellationToken)
                        End Using
                    End Using
                End Using
            End Using

            File.Move(partFile, destinationFile, True)
            progress?.Report(New UpdateDownloadProgress With {
                .BytesReceived = New FileInfo(destinationFile).Length,
                .TotalBytes = New FileInfo(destinationFile).Length,
                .BytesPerSecond = 0
            })
        Catch
            Try
                If File.Exists(partFile) Then File.Delete(partFile)
            Catch
            End Try
            Throw
        End Try
    End Function

    ''' <summary>解压更新包并启动一个等待当前进程退出的静默更新脚本。会保留用户重命名后的 EXE 文件名。</summary>
    Public Shared Sub StartInstaller(zipPath As String, targetDirectory As String,
                                     Optional currentExecutablePath As String = "")
        If Not File.Exists(zipPath) Then Throw New InvalidOperationException("更新包不存在。")

        Dim currentExe As String = If(String.IsNullOrWhiteSpace(currentExecutablePath),
                                      Path.Combine(targetDirectory, "MCLauncher.exe"),
                                      Path.GetFullPath(currentExecutablePath))
        If Not File.Exists(currentExe) Then
            Dim fallback As String = Path.Combine(targetDirectory, "MCLauncher.exe")
            If File.Exists(fallback) Then currentExe = fallback
        End If
        If Not File.Exists(currentExe) Then
            Throw New InvalidOperationException("当前程序文件不存在，无法自动更新。")
        End If
        Dim actualTarget As String = Path.GetDirectoryName(currentExe)
        If String.IsNullOrWhiteSpace(actualTarget) OrElse Not Directory.Exists(actualTarget) Then
            Throw New InvalidOperationException("当前程序目录无效。")
        End If

        Dim workDirectory As String = CreateUpdateWorkDirectory()
        Dim staging As String = Path.Combine(workDirectory, "stage")
        Directory.CreateDirectory(staging)
        Try
            ZipFile.ExtractToDirectory(zipPath, staging)
        Catch ex As Exception
            Try
                Directory.Delete(staging, True)
            Catch
            End Try
            Throw New InvalidOperationException("更新包解压失败：" & ex.Message, ex)
        End Try

        Dim sourceRoot As String = staging
        Dim sourceExe As String = Path.Combine(staging, "MCLauncher.exe")
        If Not File.Exists(sourceExe) Then
            Dim found = Directory.GetFiles(staging, "MCLauncher.exe", SearchOption.AllDirectories).FirstOrDefault()
            If found Is Nothing Then
                Throw New InvalidOperationException("更新包内没有 MCLauncher.exe。")
            End If
            sourceRoot = Path.GetDirectoryName(found)
            sourceExe = found
        End If

        Dim scriptPath As String = Path.Combine(workDirectory, "update.ps1")
        Dim logPath As String = Path.Combine(workDirectory, "update.log")
        Dim script As String =
            "$ErrorActionPreference = 'Stop'" & vbCrLf &
            "$self = $MyInvocation.MyCommand.Path" & vbCrLf &
            "$log = " & PsQuote(logPath) & vbCrLf &
            "$sourceExe = " & PsQuote(sourceExe) & vbCrLf &
            "$currentExe = " & PsQuote(currentExe) & vbCrLf &
            "$tempExe = $currentExe + '.update'" & vbCrLf &
            "try {" & vbCrLf &
            "  while (Get-Process -Id " & Process.GetCurrentProcess().Id.ToString() & " -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 500 }" & vbCrLf &
            "  Start-Sleep -Milliseconds 800" & vbCrLf &
            "  $args = @(" & PsQuote(sourceRoot) & ", " & PsQuote(actualTarget) & ", '/E', '/COPY:DAT', '/R:2', '/W:1', '/NFL', '/NDL', '/NJH', '/NJS', '/XF', 'MCLauncher.exe')" & vbCrLf &
            "  $copy = Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\robocopy.exe') -ArgumentList $args -Wait -PassThru -WindowStyle Hidden" & vbCrLf &
            "  if ($copy.ExitCode -ge 8) { throw ('robocopy 失败，退出码 ' + $copy.ExitCode) }" & vbCrLf &
            "  Copy-Item -LiteralPath $sourceExe -Destination $tempExe -Force" & vbCrLf &
            "  Move-Item -LiteralPath $tempExe -Destination $currentExe -Force" & vbCrLf &
            "  Start-Process -FilePath $currentExe" & vbCrLf &
            "  ('更新成功 ' + (Get-Date).ToString('s')) | Set-Content -LiteralPath $log -Encoding UTF8" & vbCrLf &
            "  Remove-Item -LiteralPath " & PsQuote(sourceRoot) & " -Recurse -Force -ErrorAction SilentlyContinue" & vbCrLf &
            "} catch {" & vbCrLf &
            "  if (Test-Path -LiteralPath $tempExe) { Remove-Item -LiteralPath $tempExe -Force -ErrorAction SilentlyContinue }" & vbCrLf &
            "  (('更新失败 ' + (Get-Date).ToString('s')) + [Environment]::NewLine + ($_ | Out-String)) | Set-Content -LiteralPath $log -Encoding UTF8" & vbCrLf &
            "  Add-Type -AssemblyName System.Windows.Forms" & vbCrLf &
            "  [System.Windows.Forms.MessageBox]::Show(('自动更新安装失败。' + [Environment]::NewLine + '日志：' + $log), '自动更新')" & vbCrLf &
            "} finally {" & vbCrLf &
            "  Remove-Item -LiteralPath $self -Force -ErrorAction SilentlyContinue" & vbCrLf &
            "}"
        File.WriteAllText(scriptPath, script, New UTF8Encoding(True))

        Dim startInfo As New ProcessStartInfo("powershell.exe") With {
            .Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " & Chr(34) & scriptPath & Chr(34),
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .WindowStyle = ProcessWindowStyle.Hidden
        }
        Process.Start(startInfo)
    End Sub

    Private Shared Function CreateClient(timeout As TimeSpan) As HttpClient
        Dim handler As New SocketsHttpHandler With {
            .ConnectTimeout = TimeSpan.FromSeconds(8),
            .AutomaticDecompression = DecompressionMethods.GZip Or DecompressionMethods.Deflate
        }
        Dim client As New HttpClient(handler) With {.Timeout = timeout}
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgentValue)
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json")
        Return client
    End Function

    Private Shared Function ParseVersion(tag As String) As Version
        If String.IsNullOrWhiteSpace(tag) Then Return Nothing
        Dim text As String = tag.Trim()
        If text.StartsWith("v", StringComparison.OrdinalIgnoreCase) Then text = text.Substring(1)
        Dim version As Version = Nothing
        If Not Version.TryParse(text, version) Then Return Nothing
        Return NormalizeVersion(version)
    End Function

    Private Shared Function NormalizeVersion(value As Version) As Version
        If value Is Nothing Then Return New Version(0, 0, 0, 0)
        Return New Version(value.Major, value.Minor, Math.Max(0, value.Build), Math.Max(0, value.Revision))
    End Function

    Private Shared Function GetString(element As JsonElement, propertyName As String) As String
        Dim value As JsonElement
        If element.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.String Then
            Return value.GetString()
        End If
        Return ""
    End Function

    Private Shared Function GetBool(element As JsonElement, propertyName As String) As Boolean
        Dim value As JsonElement
        Return element.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.True
    End Function

    Private Shared Function PsQuote(value As String) As String
        Return "'" & value.Replace("'", "''") & "'"
    End Function
End Class
