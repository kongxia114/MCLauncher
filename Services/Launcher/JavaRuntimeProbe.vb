Imports System.Diagnostics
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

Friend Class JavaRuntimeInfo
    Public Property MajorVersion As Integer
    Public Property Bitness As Integer
End Class

Friend NotInheritable Class JavaRuntimeProbe
    Private Sub New()
    End Sub

    Public Shared Async Function ProbeAsync(javaPath As String) As Task(Of JavaRuntimeInfo)
        Dim result As New JavaRuntimeInfo()
        Try
            Dim info As New ProcessStartInfo With {
                .FileName = javaPath,
                .Arguments = "-XshowSettings:properties -version",
                .UseShellExecute = False,
                .CreateNoWindow = True,
                .RedirectStandardOutput = True,
                .RedirectStandardError = True
            }
            Using javaProcess As New Process With {.StartInfo = info}
                If Not javaProcess.Start() Then Return result
                Dim standardOutput = javaProcess.StandardOutput.ReadToEndAsync()
                Dim standardError = javaProcess.StandardError.ReadToEndAsync()
                Using timeout As New CancellationTokenSource(TimeSpan.FromSeconds(5))
                    Try
                        Await javaProcess.WaitForExitAsync(timeout.Token).ConfigureAwait(False)
                    Catch ex As OperationCanceledException
                        Try
                            javaProcess.Kill(True)
                        Catch
                        End Try
                        Return result
                    End Try
                End Using
                Dim output As String = Await standardError.ConfigureAwait(False) & Await standardOutput.ConfigureAwait(False)

                Dim versionMatch = Regex.Match(output, "version\s+""(\d+)(?:\.(\d+))?")
                If versionMatch.Success Then
                    Dim major As Integer
                    If Integer.TryParse(versionMatch.Groups(1).Value, major) Then
                        If major = 1 AndAlso versionMatch.Groups(2).Success Then
                            Integer.TryParse(versionMatch.Groups(2).Value, major)
                        End If
                        result.MajorVersion = major
                    End If
                End If

                Dim modelMatch = Regex.Match(output, "sun\.arch\.data\.model\s*=\s*(\d+)")
                If modelMatch.Success Then
                    Integer.TryParse(modelMatch.Groups(1).Value, result.Bitness)
                Else
                    Dim archMatch = Regex.Match(output, "os\.arch\s*=\s*([^\r\n]+)")
                    If archMatch.Success Then
                        Dim arch As String = archMatch.Groups(1).Value.Trim()
                        If arch = "x86" OrElse arch = "i386" Then
                            result.Bitness = 32
                        ElseIf arch = "amd64" OrElse arch = "x86_64" OrElse arch = "aarch64" OrElse arch = "arm64" Then
                            result.Bitness = 64
                        End If
                    End If
                End If
            End Using
        Catch
        End Try
        Return result
    End Function

    Public Shared Function IsCompatible(requiredMajor As Integer, actualMajor As Integer) As Boolean
        If requiredMajor <= 0 OrElse actualMajor <= 0 Then Return True
        If requiredMajor <= 8 Then Return actualMajor = 8
        Return actualMajor >= requiredMajor
    End Function
End Class
