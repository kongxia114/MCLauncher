Imports System.Diagnostics
Imports System.Drawing
Imports System.Windows.Forms

Public Class LittleSkinLoginForm
    Inherits LauncherDialog

    Private txtAccount As TextBox
    Private txtPassword As TextBox
    Private lblStatus As Label
    Private btnLogin As GlassButton

    Public Sub New()
        MyBase.New("LittleSkin 登录", New Size(470, 286))
        BuildUi()
    End Sub

    Private Sub BuildUi()
        Dim intro As New Label With {
            .Text = "使用 LittleSkin 账号进行 Yggdrasil 外置登录。",
            .AutoSize = True,
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(42, 59, 74),
            .BackColor = Color.Transparent,
            .Location = New Point(24, 44)
        }
        Controls.Add(intro)

        AddLabel("账号 / 邮箱", 24, 82)
        txtAccount = AddTextBox(24, 104, 422)
        AddLabel("密码", 24, 140)
        txtPassword = AddTextBox(24, 162, 422)
        txtPassword.UseSystemPasswordChar = True

        lblStatus = New Label With {
            .Text = "登录后可自动加载 LittleSkin 角色皮肤。",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(94, 111, 125),
            .BackColor = Color.Transparent,
            .Location = New Point(24, 198),
            .Size = New Size(422, 38)
        }
        Controls.Add(lblStatus)

        btnLogin = New GlassButton With {
            .Text = "登录",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(34, 50, 64),
            .Location = New Point(246, 240),
            .Size = New Size(96, 32),
            .FillColor = Color.FromArgb(255, 247, 250, 252),
            .HoverFillColor = Color.FromArgb(255, 252, 254, 255),
            .PressedFillColor = Color.FromArgb(255, 218, 230, 238),
            .BorderColor = Color.FromArgb(255, 145, 165, 181),
            .CornerRadius = 4
        }
        Controls.Add(btnLogin)
        AddHandler btnLogin.Click, AddressOf LoginClicked

        Dim btnCancel As New GlassButton With {
            .Text = "取消",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(34, 50, 64),
            .Location = New Point(350, 240),
            .Size = New Size(96, 32),
            .FillColor = Color.FromArgb(255, 232, 240, 246),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 214, 226, 235),
            .BorderColor = Color.FromArgb(255, 145, 165, 181),
            .CornerRadius = 4
        }
        Controls.Add(btnCancel)
        AddHandler btnCancel.Click, Sub(sender, e) Close()

        Dim website As New LinkLabel With {
            .Text = "打开 LittleSkin 网站",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.3F),
            .LinkColor = Color.FromArgb(35, 107, 157),
            .ActiveLinkColor = Color.FromArgb(20, 80, 130),
            .VisitedLinkColor = Color.FromArgb(35, 107, 157),
            .LinkBehavior = LinkBehavior.NeverUnderline,
            .BackColor = Color.Transparent,
            .Location = New Point(24, 245)
        }
        Controls.Add(website)
        AddHandler website.LinkClicked, Sub(sender, e)
                                            Try
                                                Process.Start(New ProcessStartInfo("https://littleskin.cn") With {.UseShellExecute = True})
                                            Catch
                                            End Try
                                        End Sub

        AcceptButton = btnLogin
        CancelButton = Nothing
        AddHandler Shown, Sub(sender, e) txtAccount.Focus()
    End Sub

    Private Function AddLabel(text As String, x As Integer, y As Integer) As Label
        Dim label As New Label With {
            .Text = text,
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(45, 61, 75),
            .BackColor = Color.Transparent,
            .Location = New Point(x, y)
        }
        Controls.Add(label)
        Return label
    End Function

    Private Function AddTextBox(x As Integer, y As Integer, width As Integer) As TextBox
        Dim box As New TextBox With {
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(x, y),
            .Size = New Size(width, 26),
            .BorderStyle = BorderStyle.FixedSingle
        }
        Controls.Add(box)
        Return box
    End Function

    Private Async Sub LoginClicked(sender As Object, e As EventArgs)
        If String.IsNullOrWhiteSpace(txtAccount.Text) Then
            ShowError("请输入 LittleSkin 账号或邮箱。")
            txtAccount.Focus()
            Return
        End If
        If String.IsNullOrEmpty(txtPassword.Text) Then
            ShowError("请输入 LittleSkin 密码。")
            txtPassword.Focus()
            Return
        End If

        btnLogin.Enabled = False
        Cursor = Cursors.WaitCursor
        ShowStatus("正在连接 LittleSkin...", False)
        Try
            Dim account = Await LauncherApi.Auth.AuthenticateAsync(txtAccount.Text, txtPassword.Text)
            If IsDisposed Then Return
            Dim persisted As Boolean = LauncherApi.SetAccount(account)
            txtPassword.Clear()
            If Not persisted Then
                MessageBox.Show(Me, "登录成功，但无法将登录信息保存到本机。本次运行仍可使用，下次启动需要重新登录。",
                                "LittleSkin", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
            ShowStatus("登录成功，角色：" & account.Name, False)
            DialogResult = DialogResult.OK
            Close()
        Catch ex As LittleSkinException
            If Not IsDisposed Then ShowError(ex.Message)
        Catch ex As Exception
            If Not IsDisposed Then ShowError("登录失败：" & ex.Message)
        Finally
            Cursor = Cursors.Default
            If Not IsDisposed Then btnLogin.Enabled = True
        End Try
    End Sub

    Private Sub ShowError(message As String)
        ShowStatus(message, True)
    End Sub

    Private Sub ShowStatus(message As String, isError As Boolean)
        lblStatus.Text = message
        lblStatus.ForeColor = If(isError, Color.FromArgb(178, 52, 44), Color.FromArgb(94, 111, 125))
    End Sub
End Class
