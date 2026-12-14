Imports System.Diagnostics
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>GitHub 更新源不可用、仅站点备用源返回版本信息时的提示窗口。</summary>
Public Class UpdateSourceUnavailableForm
    Inherits LauncherDialog

    Private ReadOnly _update As UpdateInfo

    Public Sub New(update As UpdateInfo)
        MyBase.New("暂时无法访问下载源", New Size(500, 250))
        _update = update
        TitleLabel.ForeColor = Color.FromArgb(245, 250, 253)
        CloseButton.ForeColor = Color.FromArgb(232, 242, 249)
        BuildUi()
    End Sub

    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
        Dim bounds As New Rectangle(0, 0, Width, Height)
        Using brush As New LinearGradientBrush(bounds, Color.FromArgb(39, 92, 129), Color.FromArgb(24, 65, 98), LinearGradientMode.Vertical)
            e.Graphics.FillRectangle(brush, bounds)
        End Using
        Using header As New SolidBrush(Color.FromArgb(170, 18, 47, 72))
            e.Graphics.FillRectangle(header, 0, 0, Width, 31)
        End Using
        Using pen As New Pen(Color.FromArgb(120, 190, 220), 1.0F)
            e.Graphics.DrawLine(pen, 0, 30, Width, 30)
        End Using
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
            .ForeColor = Color.FromArgb(235, 244, 251),
            .BackColor = Color.Transparent,
            .Location = New Point(70, 42),
            .Size = New Size(406, 148),
            .UseMnemonic = False
        }
        Controls.Add(lblMessage)

        Dim btnOpenGitHub As New GlassButton With {
            .Text = "打开GitHub",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(226, 240, 249),
            .Location = New Point(256, 198),
            .Size = New Size(112, 32),
            .FillColor = Color.FromArgb(190, 30, 65, 93),
            .HoverFillColor = Color.FromArgb(220, 44, 85, 116),
            .PressedFillColor = Color.FromArgb(230, 21, 55, 81),
            .BorderColor = Color.FromArgb(180, 118, 166, 197),
            .CornerRadius = 4
        }
        Controls.Add(btnOpenGitHub)
        AddHandler btnOpenGitHub.Click, AddressOf OpenGitHubClicked

        Dim btnDismiss As New GlassButton With {
            .Text = "我知道了",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(226, 240, 249),
            .Location = New Point(378, 198),
            .Size = New Size(96, 32),
            .FillColor = Color.FromArgb(190, 30, 65, 93),
            .HoverFillColor = Color.FromArgb(220, 44, 85, 116),
            .PressedFillColor = Color.FromArgb(230, 21, 55, 81),
            .BorderColor = Color.FromArgb(180, 118, 166, 197),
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
