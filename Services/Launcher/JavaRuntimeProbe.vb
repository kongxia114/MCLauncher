Imports System.Diagnostics
Imports System.Text.RegularExpressions

Friend NotInheritable Class JavaRuntimeProbe
    Private Sub New()
    End Sub

    Public Shared Function GetMajorVersion(javaPath As String) As Integer
        Try
            Dim info As New ProcessStartInfo With {
                .FileName = javaPath,
                .Arguments = "-version",
                .UseShellExecute = False,
                .CreateNoWindow = True,
                .RedirectStandardOutput = True,
                .RedirectStandardError = True
            }
            Using javaProcess As Process = Process.Start(info)
                If javaProcess Is Nothing Then Return 0
                Dim output As String = javaProcess.StandardError.ReadToEnd() & javaProcess.StandardOutput.ReadToEnd()
                If Not javaProcess.WaitForExit(5000) Then
                    Try
                        javaProcess.Kill()
                    Catch
                    End Try
                End If
                Dim match = Regex.Match(output, "version\s+""(\d+)(?:\.(\d+))?")
                If Not match.Success Then Return 0
                Dim major As Integer
                If Not Integer.TryParse(match.Groups(1).Value, major) Then Return 0
                If major = 1 AndAlso match.Groups(2).Success Then
                    Integer.TryParse(match.Groups(2).Value, major)
                End If
                Return major
            End Using
        Catch
            Return 0
        End Try
    End Function

    Public Shared Function IsCompatible(requiredMajor As Integer, actualMajor As Integer) As Boolean
        If requiredMajor <= 0 OrElse actualMajor <= 0 Then Return True
        If requiredMajor <= 8 Then Return actualMajor = 8
        Return actualMajor >= requiredMajor
    End Function
End Class
