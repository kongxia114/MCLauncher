Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks

Public Class VersionInstallResult
    Public Property Success As Boolean
    Public Property Message As String = ""
    Public Property VersionId As String = ""
End Class

''' <summary>原版、Fabric、Quilt 的版本落地。安装器型加载器后续接入。</summary>
Public NotInheritable Class VersionInstallService
    Private Const Bmclapi As String = "https://bmclapi2.bangbang93.com"
    Private Const QuiltMeta As String = "https://meta.quiltmc.org"
    Private Shared ReadOnly Http As HttpClient = CreateHttpClient()

    Private Sub New()
    End Sub

    Public Shared Async Function InstallAsync(mcVersion As String, versionJsonUrl As String,
                                              loaderKey As String, loaderVersion As String,
                                              targetId As String,
                                              progress As IProgress(Of String),
                                              cancellationToken As CancellationToken) As Task(Of VersionInstallResult)
        Try
            If String.IsNullOrWhiteSpace(mcVersion) Then Throw New InvalidOperationException("Minecraft 版本为空。")
            If String.IsNullOrWhiteSpace(targetId) Then Throw New InvalidOperationException("安装名称不能为空。")
            If targetId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 Then
                Throw New InvalidOperationException("安装名称含有不能用于文件夹的字符。")
            End If

            Dim key As String = If(loaderKey, "").ToLowerInvariant()
            If key.Length = 0 Then
                Return Await InstallVanillaAsync(mcVersion, versionJsonUrl, targetId, progress, cancellationToken).ConfigureAwait(False)
            End If
            If key <> "fabric" AndAlso key <> "quilt" AndAlso key <> "forge" AndAlso key <> "neoforge" Then
                Return New VersionInstallResult With {
                    .Success = False,
                    .Message = "该加载器的官方安装器尚未接入当前版本。"
                }
            End If
            If String.IsNullOrWhiteSpace(loaderVersion) Then Throw New InvalidOperationException("请选择加载器版本。")

            If key = "forge" OrElse key = "neoforge" Then
                If key = "neoforge" AndAlso (mcVersion = "1.20.1" OrElse loaderVersion.StartsWith("47.", StringComparison.Ordinal)) Then
                    Return New VersionInstallResult With {
                        .Success = False,
                        .Message = "NeoForge 1.20.1 的客户端安装器需要专用包装，当前暂未接入；这个版本请先使用 Forge。"
                    }
                End If
                Return Await InstallWithInstallerAsync(mcVersion, versionJsonUrl, key, loaderVersion,
                                                       progress, cancellationToken).ConfigureAwait(False)
            End If

            progress?.Report("准备安装原版 " & mcVersion & "...")
            Await EnsureBaseVersionAsync(mcVersion, versionJsonUrl, progress, cancellationToken).ConfigureAwait(False)

            progress?.Report("获取 " & If(key = "fabric", "Fabric", "Quilt") & " 安装数据...")
            Dim profileUrl As String
            If key = "fabric" Then
                profileUrl = Bmclapi & "/fabric-meta/v2/versions/loader/" &
                             Uri.EscapeDataString(mcVersion) & "/" & Uri.EscapeDataString(loaderVersion) & "/profile/json"
            Else
                profileUrl = QuiltMeta & "/v3/versions/loader/" & Uri.EscapeDataString(mcVersion) & "/" &
                             Uri.EscapeDataString(loaderVersion) & "/profile/json"
            End If
            Dim profileJson As String = Await Http.GetStringAsync(profileUrl, cancellationToken).ConfigureAwait(False)
            Dim profileNode As JsonNode = JsonNode.Parse(profileJson)
            If profileNode Is Nothing Then Throw New InvalidOperationException("加载器安装数据为空。")
            Dim profile As JsonObject = profileNode.AsObject()
            If profile("libraries") Is Nothing Then Throw New InvalidOperationException("加载器安装数据缺少库列表。")
            profile("id") = targetId
            profile("inheritsFrom") = mcVersion
            Dim versionDir As String = Path.Combine(LauncherApi.MinecraftDirectory, "versions", targetId)
            Directory.CreateDirectory(versionDir)
            Dim versionFile As String = Path.Combine(versionDir, targetId & ".json")
            File.WriteAllText(versionFile, profile.ToJsonString(New JsonSerializerOptions With {.WriteIndented = True}),
                              New Text.UTF8Encoding(False))

            progress?.Report("加载器安装完成：" & targetId & "，开始补装 Fabric API...")
            Dim apiMessage As String = Await TryInstallFabricApiAsync(mcVersion, targetId, progress, cancellationToken).ConfigureAwait(False)
            Dim message As String = "已安装 " & targetId & "。库文件将在启动时自动补全。"
            If Not String.IsNullOrWhiteSpace(apiMessage) Then message &= " " & apiMessage
            progress?.Report("安装完成：" & targetId)
            Return New VersionInstallResult With {
                .Success = True,
                .Message = message,
                .VersionId = targetId
            }
        Catch ex As Exception
            Return New VersionInstallResult With {.Success = False, .Message = ex.Message}
        End Try
    End Function

    Private Shared Async Function TryInstallFabricApiAsync(mcVersion As String, versionId As String,
                                                           progress As IProgress(Of String),
                                                           cancellationToken As CancellationToken) As Task(Of String)
        Try
            progress?.Report("匹配 Fabric API 版本...")
            Dim apiVersion = Await ModrinthService.GetCompatibleVersionAsync("fabric-api", mcVersion, "fabric").ConfigureAwait(False)
            If apiVersion Is Nothing OrElse apiVersion.PrimaryFile Is Nothing Then
                Return "未找到匹配的 Fabric API，可稍后手动安装。"
            End If
            Dim apiFile = apiVersion.PrimaryFile
            Dim settings As LauncherSettings
            Try
                settings = LauncherApi.LoadSettings()
            Catch
                settings = New LauncherSettings()
            End Try
            Dim modsDirectory As String
            If settings.SaveToVersion Then
                modsDirectory = Path.Combine(LauncherApi.MinecraftDirectory, "versions", versionId, "mods")
            Else
                modsDirectory = Path.Combine(LauncherApi.MinecraftDirectory, "mods")
            End If
            Directory.CreateDirectory(modsDirectory)
            Dim destination As String = Path.Combine(modsDirectory, Path.GetFileName(apiFile.FileName))
            If File.Exists(destination) Then Return "Fabric API 已存在，跳过下载。"
            progress?.Report("下载 Fabric API " & apiVersion.VersionNumber & "...")
            Dim percentProgress As New Progress(Of Integer)(Sub(value)
                                                                progress?.Report("下载 Fabric API " & value & "%")
                                                            End Sub)
            Await ModrinthService.DownloadFileAsync(apiFile.Url, modsDirectory, apiFile.FileName,
                                                     percentProgress, cancellationToken).ConfigureAwait(False)
            Return "已自动安装 Fabric API " & apiVersion.VersionNumber & "。"
        Catch ex As Exception
            Return "Fabric API 自动安装失败：" & ex.Message
        End Try
    End Function

    Private Shared Async Function InstallVanillaAsync(mcVersion As String, versionJsonUrl As String,
                                                      targetId As String,
                                                      progress As IProgress(Of String),
                                                      cancellationToken As CancellationToken) As Task(Of VersionInstallResult)
        progress?.Report("下载 Minecraft " & mcVersion & " 版本信息...")
        If String.IsNullOrWhiteSpace(versionJsonUrl) Then
            Throw New InvalidOperationException("当前版本缺少元数据地址，请刷新版本列表后重试。")
        End If
        Dim json As String = Await Http.GetStringAsync(versionJsonUrl, cancellationToken).ConfigureAwait(False)
        Dim node As JsonNode = JsonNode.Parse(json)
        If node Is Nothing Then Throw New InvalidOperationException("版本信息为空。")
        Dim root As JsonObject = node.AsObject()
        root("id") = targetId

        Dim versionDir As String = Path.Combine(LauncherApi.MinecraftDirectory, "versions", targetId)
        Directory.CreateDirectory(versionDir)
        Dim versionFile As String = Path.Combine(versionDir, targetId & ".json")
        File.WriteAllText(versionFile, root.ToJsonString(New JsonSerializerOptions With {.WriteIndented = True}),
                          New Text.UTF8Encoding(False))

        Dim clientUrl As String = ""
        Dim downloads As JsonObject = TryCast(root("downloads"), JsonObject)
        Dim client As JsonObject = If(downloads Is Nothing, Nothing, TryCast(downloads("client"), JsonObject))
        If client IsNot Nothing AndAlso client("url") IsNot Nothing Then
            clientUrl = client("url").GetValue(Of String)()
        End If

        Dim jarPath As String = Path.Combine(versionDir, targetId & ".jar")
        If Not String.IsNullOrWhiteSpace(clientUrl) Then
            progress?.Report("下载客户端 jar...")
            Await DownloadFileAsync(clientUrl, jarPath, cancellationToken).ConfigureAwait(False)
        End If

        progress?.Report("安装完成：" & targetId)
        Return New VersionInstallResult With {
            .Success = True,
            .Message = "已安装 Minecraft " & targetId & "。资源文件和库文件将在启动时自动补全。",
            .VersionId = targetId
        }
    End Function

    Private Shared Async Function EnsureBaseVersionAsync(mcVersion As String, versionJsonUrl As String,
                                                         progress As IProgress(Of String),
                                                         cancellationToken As CancellationToken) As Task
        Dim versionFile As String = Path.Combine(LauncherApi.MinecraftDirectory, "versions", mcVersion, mcVersion & ".json")
        If File.Exists(versionFile) Then Return
        progress?.Report("补装原版 " & mcVersion & "...")
        If String.IsNullOrWhiteSpace(versionJsonUrl) Then
            Throw New InvalidOperationException("缺少原版版本信息地址，无法安装加载器。")
        End If
        Dim json As String = Await Http.GetStringAsync(versionJsonUrl, cancellationToken).ConfigureAwait(False)
        Dim versionDir As String = Path.Combine(LauncherApi.MinecraftDirectory, "versions", mcVersion)
        Directory.CreateDirectory(versionDir)
        File.WriteAllText(Path.Combine(versionDir, mcVersion & ".json"), json, New Text.UTF8Encoding(False))
    End Function

    Private Shared Async Function InstallWithInstallerAsync(mcVersion As String, versionJsonUrl As String,
                                                            loaderKey As String, loaderVersion As String,
                                                            progress As IProgress(Of String),
                                                            cancellationToken As CancellationToken) As Task(Of VersionInstallResult)
        Dim root As String = LauncherApi.MinecraftDirectory
        progress?.Report("准备安装原版 " & mcVersion & "...")
        Await EnsureBaseVersionAsync(mcVersion, versionJsonUrl, progress, cancellationToken).ConfigureAwait(False)
        EnsureLauncherProfiles(root)

        progress?.Report("查找可用的 Java...")
        Dim candidates = Await JavaRuntimeLocator.ScanAsync().ConfigureAwait(False)
        Dim javaPath As String = SelectInstallerJava(candidates, mcVersion)
        If String.IsNullOrWhiteSpace(javaPath) Then
            Throw New InvalidOperationException("未找到可用的 Java，无法运行 " &
                                                If(loaderKey = "forge", "Forge", "NeoForge") & " 安装器。")
        End If

        Dim installerAddress As String = InstallerUrl(mcVersion, loaderKey, loaderVersion)
        Dim workDir As String = InstallerWorkDirectory(root)
        Dim installerTemp As String = Path.Combine(workDir, "temp")
        Directory.CreateDirectory(installerTemp)
        Dim installerJar As String = Path.Combine(workDir, loaderKey & "-" & loaderVersion & "-installer.jar")
        progress?.Report("下载 " & If(loaderKey = "forge", "Forge", "NeoForge") & " 安装器...")
        Await DownloadFileAsync(installerAddress, installerJar, cancellationToken).ConfigureAwait(False)

        progress?.Report("运行安装器，首次安装可能需要几分钟...")
        Dim startTime As DateTime = DateTime.Now
        Dim exitCode As Integer = Await Task.Run(Function()
                                                     Dim psi As New ProcessStartInfo With {
                                                         .FileName = javaPath,
                                                         .WorkingDirectory = workDir,
                                                         .UseShellExecute = False,
                                                         .CreateNoWindow = True,
                                                         .RedirectStandardOutput = True,
                                                         .RedirectStandardError = True,
                                                         .StandardOutputEncoding = Encoding.UTF8,
                                                         .StandardErrorEncoding = Encoding.UTF8
                                                     }
                                                     psi.Environment("TEMP") = installerTemp
                                                     psi.Environment("TMP") = installerTemp
                                                     psi.ArgumentList.Add("-Djava.io.tmpdir=" & installerTemp)
                                                     psi.ArgumentList.Add("-jar")
                                                     psi.ArgumentList.Add(installerJar)
                                                     psi.ArgumentList.Add("--installClient")
                                                     psi.ArgumentList.Add(root)
                                                     If loaderKey = "neoforge" Then
                                                         psi.ArgumentList.Add("--mirror")
                                                         psi.ArgumentList.Add("https://bmclapi2.bangbang93.com/maven/")
                                                     End If
                                                     Using process As New Process With {.StartInfo = psi}
                                                         Dim lines As Integer = 0
                                                         Dim lastLine As String = ""
                                                         Dim lastReport As DateTime = DateTime.MinValue
                                                         AddHandler process.OutputDataReceived,
                                                             Sub(sender, args)
                                                                 If String.IsNullOrWhiteSpace(args.Data) Then Return
                                                                 lines += 1
                                                                 lastLine = args.Data
                                                                 If (DateTime.UtcNow - lastReport).TotalMilliseconds > 900 Then
                                                                     lastReport = DateTime.UtcNow
                                                                     progress?.Report("安装器运行中：" & ShortLine(lastLine))
                                                                 End If
                                                             End Sub
                                                         AddHandler process.ErrorDataReceived,
                                                             Sub(sender, args)
                                                                 If String.IsNullOrWhiteSpace(args.Data) Then Return
                                                                 lines += 1
                                                                 lastLine = args.Data
                                                                 If (DateTime.UtcNow - lastReport).TotalMilliseconds > 900 Then
                                                                     lastReport = DateTime.UtcNow
                                                                     progress?.Report("安装器运行中：" & ShortLine(lastLine))
                                                                 End If
                                                             End Sub
                                                         process.Start()
                                                         process.BeginOutputReadLine()
                                                         process.BeginErrorReadLine()
                                                         If Not process.WaitForExit(30 * 60 * 1000) Then
                                                             Try
                                                                 process.Kill(True)
                                                             Catch
                                                             End Try
                                                             Throw New TimeoutException("安装器运行超过 30 分钟，已终止。")
                                                         End If
                                                         process.WaitForExit()
                                                         Return process.ExitCode
                                                     End Using
                                                 End Function, cancellationToken).ConfigureAwait(False)
        Try
            File.Delete(installerJar)
        Catch
        End Try
        If exitCode <> 0 Then
            Throw New InvalidOperationException("安装器返回错误代码 " & exitCode & "。日志：" & installerJar & ".log")
        End If

        Dim actualId As String = FindInstalledForgeVersion(root, mcVersion, loaderKey, startTime)
        If String.IsNullOrWhiteSpace(actualId) Then
            Throw New InvalidOperationException("安装器结束了，但没有找到新版本目录。")
        End If
        progress?.Report("安装完成：" & actualId)
        Return New VersionInstallResult With {
            .Success = True,
            .Message = "已安装 " & actualId & "。启动时仍会补全缺失的库和资源文件。",
            .VersionId = actualId
        }
    End Function

    Private Shared Function InstallerWorkDirectory(root As String) As String
        Dim candidates = {
            Path.Combine(root, ".mclauncher", "installers"),
            Path.Combine(AppContext.BaseDirectory, ".installer-cache"),
            Path.Combine(Path.GetTempPath(), "MCLauncherInstallers-" & Guid.NewGuid().ToString("N"))
        }
        For Each candidate In candidates
            Try
                Directory.CreateDirectory(candidate)
                Return candidate
            Catch
            End Try
        Next
        Throw New InvalidOperationException("无法创建安装器临时目录。")
    End Function

    Private Shared Function SelectInstallerJava(candidates As List(Of JavaRuntimeCandidate), mcVersion As String) As String
        If candidates Is Nothing OrElse candidates.Count = 0 Then Return ""
        Dim required As Integer = 17
        Dim parts = mcVersion.Split("."c)
        Dim major As Integer
        Dim minor As Integer
        If parts.Length >= 2 AndAlso Integer.TryParse(parts(0), major) AndAlso Integer.TryParse(parts(1), minor) Then
            If major >= 26 Then
                required = 25
            ElseIf minor <= 16 Then
                required = 8
            ElseIf minor <= 20 Then
                required = 17
            Else
                required = 21
            End If
        End If
        Dim exact = candidates.Where(Function(item) item.MajorVersion = required).OrderByDescending(Function(item) item.Bitness).FirstOrDefault()
        If exact IsNot Nothing Then Return exact.Path
        Dim higher = candidates.Where(Function(item) item.MajorVersion > required).OrderBy(Function(item) item.MajorVersion).FirstOrDefault()
        If higher IsNot Nothing Then Return higher.Path
        Return candidates.OrderByDescending(Function(item) item.MajorVersion).First().Path
    End Function

    Private Shared Function InstallerUrl(mcVersion As String, loaderKey As String, loaderVersion As String) As String
        If loaderKey = "forge" Then
            Return Bmclapi & "/forge/download?mcversion=" & Uri.EscapeDataString(mcVersion) &
                   "&version=" & Uri.EscapeDataString(loaderVersion) & "&category=installer&format=jar"
        End If
        Dim package As String = If(mcVersion = "1.20.1" OrElse loaderVersion.StartsWith("47.", StringComparison.Ordinal),
                                   "forge", "neoforge")
        Dim artifact As String = loaderVersion
        If package = "forge" AndAlso Not loaderVersion.StartsWith(mcVersion & "-", StringComparison.Ordinal) Then
            artifact = mcVersion & "-" & loaderVersion
        End If
        Return "https://bmclapi2.bangbang93.com/maven/net/neoforged/" & package & "/" & artifact & "/" &
               package & "-" & artifact & "-installer.jar"
    End Function

    Private Shared Function FindInstalledForgeVersion(root As String, mcVersion As String, loaderKey As String,
                                                       started As DateTime) As String
        Dim versionsRoot As String = Path.Combine(root, "versions")
        If Not Directory.Exists(versionsRoot) Then Return ""
        Try
            Dim matches = Directory.GetDirectories(versionsRoot).
                Where(Function(dir)
                          Dim name = Path.GetFileName(dir)
                          Return name.IndexOf(loaderKey, StringComparison.OrdinalIgnoreCase) >= 0 AndAlso
                                 File.Exists(Path.Combine(dir, name & ".json")) AndAlso
                                 (name.IndexOf(mcVersion, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                  Directory.GetLastWriteTimeUtc(dir) >= started.AddMinutes(-1))
                      End Function).
                OrderByDescending(Function(dir) Directory.GetLastWriteTimeUtc(dir)).
                ToList()
            If matches.Count > 0 Then Return Path.GetFileName(matches(0))
        Catch
        End Try
        Return ""
    End Function

    Private Shared Sub EnsureLauncherProfiles(root As String)
        Directory.CreateDirectory(root)
        Dim profilePath As String = Path.Combine(root, "launcher_profiles.json")
        If File.Exists(profilePath) Then Return
        Dim json As String = "{""profiles"":{},""settings"":{""enableSnapshots"":false,""enableAdvanced"":false},""version"":3}"
        File.WriteAllText(profilePath, json, New UTF8Encoding(False))
    End Sub

    Private Shared Function ShortLine(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return ""
        value = value.Trim()
        If value.Length > 90 Then Return value.Substring(0, 90) & "..."
        Return value
    End Function

    Private Shared Async Function DownloadFileAsync(url As String, destination As String,
                                                    cancellationToken As CancellationToken) As Task
        Using response As HttpResponseMessage = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(False)
            response.EnsureSuccessStatusCode()
            Using input As Stream = Await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(False)
                Using output As New FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                    Await input.CopyToAsync(output, 81920, cancellationToken).ConfigureAwait(False)
                End Using
            End Using
        End Using
    End Function

    Private Shared Function CreateHttpClient() As HttpClient
        Dim handler As New HttpClientHandler()
        Dim proxyValue As String = Environment.GetEnvironmentVariable("HTTPS_PROXY")
        If String.IsNullOrWhiteSpace(proxyValue) Then proxyValue = Environment.GetEnvironmentVariable("HTTP_PROXY")
        If Not String.IsNullOrWhiteSpace(proxyValue) Then
            Try
                handler.Proxy = New WebProxy(proxyValue)
                handler.UseProxy = True
            Catch
            End Try
        End If
        Dim client As New HttpClient(handler) With {.Timeout = TimeSpan.FromMinutes(10)}
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MCLauncher/5.1.3 (https://github.com/kongxia114/MCLauncher)")
        Return client
    End Function
End Class
