Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices

Namespace My
    ' The following events are available for MyApplication:
    ' Startup: Raised when the application starts, before the startup form is created.
    ' Shutdown: Raised after all application forms are closed. This event is not raised if the application terminates abnormally.
    ' UnhandledException: Raised if the application encounters an unhandled exception.
    ' StartupNextInstance: Raised when launching a single-instance application and the application is already active.
    ' NetworkAvailabilityChanged: Raised when the network connection is connected or disconnected.

    ' **NEW** ApplyApplicationDefaults: Raised when the application queries default values to be set for the application.

    ' Example:
    ' Private Sub MyApplication_ApplyApplicationDefaults(sender As Object, e As ApplyApplicationDefaultsEventArgs) Handles Me.ApplyApplicationDefaults
    '
    '   ' Setting the application-wide default Font:
    '   e.Font = New Font(FontFamily.GenericSansSerif, 12, FontStyle.Regular)
    '
    '   ' Setting the HighDpiMode for the Application:
    '   e.HighDpiMode = HighDpiMode.PerMonitorV2
    '
    '   ' If a splash dialog is used, this sets the minimum display time:
    '   e.MinimumSplashScreenDisplayTime = 4000
    ' End Sub

    Partial Friend Class MyApplication

        ''' <summary>
        ''' 保持 SystemAware 避免 Windows 对整窗做位图放大；字体由 UiDraw 固定为像素字号，
        ''' 因此窗口、控件和文字都不随系统 DPI 放大，避免高 DPI 下文字裁切。
        ''' </summary>
        Private Sub MyApplication_ApplyApplicationDefaults(sender As Object, e As ApplyApplicationDefaultsEventArgs) Handles Me.ApplyApplicationDefaults
            e.HighDpiMode = HighDpiMode.SystemAware
        End Sub

        Private Sub MyApplication_UnhandledException(sender As Object, e As UnhandledExceptionEventArgs) Handles Me.UnhandledException
            Dim logPath As String = Path.Combine(AppContext.BaseDirectory, "launcher-crash.log")
            Try
                File.AppendAllText(logPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & " " & e.Exception.ToString() & vbCrLf,
                    Text.Encoding.UTF8)
            Catch
            End Try
            Try
                MessageBox.Show("启动器遇到未处理的错误。" & vbCrLf & vbCrLf &
                                e.Exception.Message & vbCrLf & vbCrLf &
                                "错误日志：" & logPath,
                                "MCLauncher", MessageBoxButtons.OK, MessageBoxIcon.Error)
            Catch
            End Try
        End Sub

    End Class
End Namespace
