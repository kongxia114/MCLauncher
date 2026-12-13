Imports System.Drawing
Imports System.IO
Imports System.Reflection

''' <summary>读取嵌入在 EXE 内的背景资源，避免发布包依赖外部 Images 文件夹。</summary>
Public NotInheritable Class EmbeddedAssets
    Public Const MainBackground1 As String = "MCLauncher.Images.bg1.jpg"
    Public Const MainBackground2 As String = "MCLauncher.Images.bg2.jpg"
    Public Const DialogBackground As String = "MCLauncher.Images.Dialogs.dialog-bg.jpg"

    Private Sub New()
    End Sub

    Public Shared Function LoadImage(resourceName As String, Optional fallbackFile As String = "") As Image
        Try
            Using stream As Stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
                If stream IsNot Nothing Then
                    Using source As Image = Image.FromStream(stream)
                        Return New Bitmap(source)
                    End Using
                End If
            End Using
        Catch
        End Try

        Try
            If Not String.IsNullOrWhiteSpace(fallbackFile) AndAlso File.Exists(fallbackFile) Then
                Using source As Image = Image.FromFile(fallbackFile)
                    Return New Bitmap(source)
                End Using
            End If
        Catch
        End Try
        Return Nothing
    End Function
End Class
