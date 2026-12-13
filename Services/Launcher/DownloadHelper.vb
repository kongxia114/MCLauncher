Imports System.Collections.Generic
Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Threading.Tasks

Friend NotInheritable Class DownloadHelper
    Private Shared ReadOnly Http As HttpClient = CreateClient()
    Private Shared ReadOnly VerifiedFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private Shared ReadOnly VerifiedGate As New Object()

    Private Sub New()
    End Sub

    Private Shared Function CreateClient() As HttpClient
        Dim handler As New HttpClientHandler With {
            .AutomaticDecompression = DecompressionMethods.GZip Or DecompressionMethods.Deflate
        }
        Dim client As New HttpClient(handler)
        client.Timeout = TimeSpan.FromMinutes(5)
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MCLauncher/5.31")
        Return client
    End Function

    Public Shared Async Function EnsureFileAsync(url As String, destination As String, expectedSha1 As String,
                                                 size As Long, progress As IProgress(Of String),
                                                 description As String) As Task
        If File.Exists(destination) Then
            If String.IsNullOrWhiteSpace(expectedSha1) Then
                If size <= 0 OrElse New FileInfo(destination).Length = size Then Return
            Else
                SyncLock VerifiedGate
                    If VerifiedFiles.Contains(destination) Then Return
                End SyncLock
                If String.Equals(HashSha1(destination), expectedSha1, StringComparison.OrdinalIgnoreCase) Then
                    SyncLock VerifiedGate
                        VerifiedFiles.Add(destination)
                    End SyncLock
                    Return
                End If
            End If
        End If

        If String.IsNullOrWhiteSpace(url) Then
            Throw New InvalidOperationException("缺少文件且没有可用的下载地址：" & destination)
        End If
        Directory.CreateDirectory(Path.GetDirectoryName(destination))
        progress?.Report("下载 " & description & "...")

        Dim temporary As String = destination & ".part"
        Dim lastError As Exception = Nothing
        For attempt As Integer = 1 To 2
            Try
                Using response = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(False)
                    If Not response.IsSuccessStatusCode Then
                        Throw New HttpRequestException("HTTP " & CInt(response.StatusCode) & " (" & response.ReasonPhrase & ")")
                    End If
                    Using input = Await response.Content.ReadAsStreamAsync().ConfigureAwait(False)
                        Using output = New FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None)
                            Await input.CopyToAsync(output).ConfigureAwait(False)
                        End Using
                    End Using
                End Using

                If Not String.IsNullOrWhiteSpace(expectedSha1) Then
                    Dim actual As String = HashSha1(temporary)
                    If Not String.Equals(actual, expectedSha1, StringComparison.OrdinalIgnoreCase) Then
                        Throw New InvalidDataException("SHA-1 校验失败：" & description)
                    End If
                End If
                If size > 0 AndAlso New FileInfo(temporary).Length <> size Then
                    Throw New InvalidDataException("文件大小不一致：" & description)
                End If

                If File.Exists(destination) Then File.Delete(destination)
                File.Move(temporary, destination)
                SyncLock VerifiedGate
                    VerifiedFiles.Add(destination)
                End SyncLock
                Return
            Catch ex As Exception
                lastError = ex
                If File.Exists(temporary) Then
                    Try
                        File.Delete(temporary)
                    Catch
                    End Try
                End If
            End Try

            If attempt < 2 Then Await Task.Delay(500).ConfigureAwait(False)
        Next

        Throw New InvalidOperationException("下载失败：" & description & "。" & If(lastError IsNot Nothing, lastError.Message, ""), lastError)
    End Function

    Public Shared Function HashSha1(path As String) As String
        Using sha = SHA1.Create()
            Using stream = File.OpenRead(path)
                Return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant()
            End Using
        End Using
    End Function

    Public Shared Function HashSha256(path As String) As String
        Using sha = SHA256.Create()
            Using stream = File.OpenRead(path)
                Return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant()
            End Using
        End Using
    End Function
End Class
