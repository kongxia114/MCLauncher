Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Text
Imports System.Text.Json
Imports System.Threading.Tasks

Friend Class AuthlibInjection
    Public Property JarPath As String = ""
    Public Property ApiRoot As String = LittleSkinAuthService.DefaultApiRoot
    Public Property PrefetchedMetadata As String = ""
End Class

''' <summary>获取并校验 authlib-injector，提供 LittleSkin 外置登录所需的 javaagent。</summary>
Friend NotInheritable Class AuthlibInjectorProvider
    Private Const OfficialMetadataUrl As String = "https://authlib-injector.yushi.moe/artifact/latest.json"
    Private Const MirrorMetadataUrl As String = "https://bmclapi2.bangbang93.com/mirrors/authlib-injector/artifact/latest.json"

    Private Shared ReadOnly Http As HttpClient = CreateClient()
    Private Shared ReadOnly CacheDirectory As String =
        Path.Combine(LauncherPaths.DataDirectory, "cache", "authlib-injector")

    Private Sub New()
    End Sub

    Private Shared Function CreateClient() As HttpClient
        Dim client As New HttpClient()
        client.Timeout = TimeSpan.FromSeconds(30)
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MCLauncher/5.31")
        Return client
    End Function

    Public Shared Async Function EnsureAsync(progress As IProgress(Of String)) As Task(Of AuthlibInjection)
        Directory.CreateDirectory(CacheDirectory)
        Dim metadata As Metadata = Nothing
        Dim metadataError As Exception = Nothing

        For Each metadataUrl In {OfficialMetadataUrl, MirrorMetadataUrl}
            Try
                metadata = Await FetchMetadataAsync(metadataUrl).ConfigureAwait(False)
                If metadata IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(metadata.DownloadUrl) Then Exit For
            Catch ex As Exception
                metadataError = ex
            End Try
        Next

        Dim jarPath As String
        If metadata IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(metadata.DownloadUrl) Then
            Dim fileName As String = Path.GetFileName(New Uri(metadata.DownloadUrl).LocalPath)
            If Not IsSafeFileName(fileName) Then fileName = "authlib-injector-" & SafeVersion(metadata.Version) & ".jar"
            jarPath = Path.Combine(CacheDirectory, fileName)
            If Not File.Exists(jarPath) OrElse
               (Not String.IsNullOrWhiteSpace(metadata.Sha256) AndAlso
                Not String.Equals(DownloadHelper.HashSha256(jarPath), metadata.Sha256, StringComparison.OrdinalIgnoreCase)) Then
                progress?.Report("下载 authlib-injector...")
                Dim candidates As New List(Of String) From {metadata.DownloadUrl}
                If metadata.BuildNumber > 0 AndAlso Not String.IsNullOrWhiteSpace(metadata.Version) Then
                    candidates.Add("https://authlib-injector.yushi.moe/artifact/" & metadata.BuildNumber.ToString() &
                                   "/authlib-injector-" & metadata.Version & ".jar")
                    candidates.Add("https://bmclapi2.bangbang93.com/mirrors/authlib-injector/artifact/" &
                                   metadata.BuildNumber.ToString() & "/authlib-injector-" & metadata.Version & ".jar")
                End If
                Dim downloadError As Exception = Nothing
                Dim downloaded As Boolean = False
                For Each candidate In candidates.Distinct(StringComparer.OrdinalIgnoreCase)
                    Try
                        Await DownloadAsync(candidate, jarPath).ConfigureAwait(False)
                        downloaded = True
                        Exit For
                    Catch ex As Exception
                        downloadError = ex
                    End Try
                Next
                If Not downloaded Then
                    Throw New InvalidOperationException("下载 authlib-injector 失败，请检查网络连接。" &
                                                        If(downloadError IsNot Nothing, " " & downloadError.Message, ""))
                End If
            End If
            If Not String.IsNullOrWhiteSpace(metadata.Sha256) AndAlso
               Not String.Equals(DownloadHelper.HashSha256(jarPath), metadata.Sha256, StringComparison.OrdinalIgnoreCase) Then
                Try
                    File.Delete(jarPath)
                Catch
                End Try
                Throw New InvalidOperationException("authlib-injector 校验失败，请稍后重试。")
            End If
        Else
            jarPath = FindCachedJar()
            If String.IsNullOrWhiteSpace(jarPath) Then
                Dim detail As String = If(metadataError IsNot Nothing, " " & metadataError.Message, "")
                Throw New InvalidOperationException("无法下载 authlib-injector，请检查网络连接。" & detail)
            End If
        End If

        Dim prefetched As String = Await FetchPrefetchedMetadataAsync().ConfigureAwait(False)
        Return New AuthlibInjection With {
            .JarPath = jarPath,
            .ApiRoot = LittleSkinAuthService.DefaultApiRoot,
            .PrefetchedMetadata = prefetched
        }
    End Function

    Private Shared Async Function FetchMetadataAsync(url As String) As Task(Of Metadata)
        Using response = Await Http.GetAsync(url).ConfigureAwait(False)
            If Not response.IsSuccessStatusCode Then Return Nothing
            Dim body As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
            Using document = JsonDocument.Parse(body)
                Dim root = document.RootElement
                Dim result As New Metadata With {
                    .Version = GetString(root, "version"),
                    .DownloadUrl = GetString(root, "download_url")
                }
                Dim buildElement As JsonElement
                If root.TryGetProperty("build_number", buildElement) AndAlso buildElement.ValueKind = JsonValueKind.Number Then
                    Dim buildNumber As Integer
                    If buildElement.TryGetInt32(buildNumber) Then result.BuildNumber = buildNumber
                End If
                Dim checksums As JsonElement
                If root.TryGetProperty("checksums", checksums) AndAlso checksums.ValueKind = JsonValueKind.Object Then
                    result.Sha256 = GetString(checksums, "sha256")
                End If
                Return result
            End Using
        End Using
    End Function

    Private Shared Async Function DownloadAsync(url As String, destination As String) As Task
        Dim temporary As String = destination & ".part"
        Try
            Using response = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(False)
                response.EnsureSuccessStatusCode()
                Using input = Await response.Content.ReadAsStreamAsync().ConfigureAwait(False)
                    Using output As New FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None)
                        Await input.CopyToAsync(output).ConfigureAwait(False)
                    End Using
                End Using
            End Using
            If File.Exists(destination) Then File.Delete(destination)
            File.Move(temporary, destination)
        Catch ex As Exception
            If File.Exists(temporary) Then
                Try
                    File.Delete(temporary)
                Catch
                End Try
            End If
            Throw New InvalidOperationException("下载 authlib-injector 失败：" & ex.Message, ex)
        End Try
    End Function

    Private Shared Async Function FetchPrefetchedMetadataAsync() As Task(Of String)
        Try
            Using response = Await Http.GetAsync(LittleSkinAuthService.DefaultApiRoot).ConfigureAwait(False)
                If Not response.IsSuccessStatusCode Then Return ""
                Dim body As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                If String.IsNullOrWhiteSpace(body) Then Return ""
                Return Convert.ToBase64String(Encoding.UTF8.GetBytes(body))
            End Using
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function FindCachedJar() As String
        Try
            If Not Directory.Exists(CacheDirectory) Then Return ""
            Return Directory.GetFiles(CacheDirectory, "authlib-injector-*.jar").
                OrderByDescending(Function(path) File.GetLastWriteTimeUtc(path)).
                FirstOrDefault()
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function GetString(element As JsonElement, propertyName As String) As String
        Dim value As JsonElement
        If element.ValueKind = JsonValueKind.Object AndAlso element.TryGetProperty(propertyName, value) AndAlso
           value.ValueKind = JsonValueKind.String Then Return value.GetString()
        Return ""
    End Function

    Private Shared Function IsSafeFileName(value As String) As Boolean
        If String.IsNullOrWhiteSpace(value) OrElse value = "." OrElse value = ".." Then Return False
        If value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse value.Contains("\") OrElse value.Contains("/") Then
            Return False
        End If
        Return True
    End Function

    Private Shared Function SafeVersion(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return "latest"
        For Each ch In value
            If Not (Char.IsDigit(ch) OrElse ch = "."c OrElse ch = "-"c) Then Return "latest"
        Next
        Return value
    End Function

    Private Class Metadata
        Public Property Version As String = ""
        Public Property DownloadUrl As String = ""
        Public Property Sha256 As String = ""
        Public Property BuildNumber As Integer
    End Class
End Class
