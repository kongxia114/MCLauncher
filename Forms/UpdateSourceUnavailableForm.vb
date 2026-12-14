Imports System.Diagnostics
Imports System.Drawing
Imports System.Windows.Forms

''' <summary>GitHub 更新源不可用、仅站点备用源返回版本信息时的提示窗口。</summary>
Public Class UpdateSourceUnavailableForm
    Inherits LauncherDialog

    Private ReadOnly _update As UpdateInfo

    Public Sub New(update As UpdateInfo)
        MyBase.New("暂时无法访问下载源", New Size(500, 250))
        _update = update
        BuildUi()
    End Sub

    Private Sub BuildUi()
        Dim icon As New PictureBox With {
            .Image = SystemIcons.Information.ToBitmap(),
            .SizeMode = PictureBoxSizeMode.Zoom,
            .Size = New Size(32, 32),
            .Location = New Point(24, 52),
            .BackColor = Color.Transparent,
            .TabStop = False
        }
        Controls.Add(icon)

        Dim versionText As String = If(String.IsNullOrWhiteSpace(_update.TagName),
                                       "v" & _update.Version.ToString(3), _update.TagName)
        Dim message As String =
            "发现新版本 " & versionText & "（当前版本 v" & BuildInfo.Version & "）。" & vbCrLf & vbCrLf &
            "当前无法访问 GitHub 下载源。" & vbCrLf &
            "站点备用源只提供版本信息，安装包仍需从 GitHub 获取。" & vbCrLf & vbCrLf &
            "可以稍后重试，或打开 GitHub Release 页面手动下载。"
        Dim lblMessage As New Label With {
            .Text = message,
            .AutoSize = False,
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(42, 59, 74),
            .BackColor = Color.Transparent,
            .Location = New Point(70, 42),
            .Size = New Size(406, 148),
            .UseMnemonic = False
        }
        Controls.Add(lblMessage)

        Dim btnOpenGitHub As New GlassButton With {
            .Text = "打开GitHub",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(34, 50, 64),
            .Location = New Point(256, 198),
            .Size = New Size(112, 32),
            .FillColor = Color.FromArgb(255, 238, 246, 251),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 215, 228, 237),
            .BorderColor = Color.FromArgb(255, 145, 165, 181),
            .CornerRadius = 4
        }
        Controls.Add(btnOpenGitHub)
        AddHandler btnOpenGitHub.Click, AddressOf OpenGitHubClicked

        Dim btnDismiss As New GlassButton With {
            .Text = "我知道了",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(34, 50, 64),
            .Location = New Point(378, 198),
            .Size = New Size(96, 32),
            .FillColor = Color.FromArgb(255, 247, 250, 252),
            .HoverFillColor = Color.FromArgb(255, 252, 254, 255),
            .PressedFillColor = Color.FromArgb(255, 218, 230, 238),
            .BorderColor = Color.FromArgb(255, 145, 165, 181),
            .CornerRadius = 4
        }
        Controls.Add(btnDismiss)
        AddHandler btnDismiss.Click, Sub(sender, e) Close()

        AcceptButton = btnDismiss
        CancelButton = btnDismiss
    End Sub

    Private Sub OpenGitHubClicked(sender As Object, e As EventArgs)
        Dim url As String = If(String.IsNullOrWhiteSpace(_update.ReleaseUrl),
                               BuildInfo.RepositoryUrl, _update.ReleaseUrl)
        Try
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch ex As Exception
            MessageBox.Show(Me, "无法打开 GitHub 页面：" & ex.Message, "打开 GitHub",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End Try
        Close()
    End Sub
End Class
