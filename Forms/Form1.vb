Imports System.Diagnostics
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks

Public Class Form1
    Private Const WindowWidth As Integer = 900
    Private Const WindowHeight As Integer = 563
    Private Const DesignScale As Single = 1.25F

    Private WithEvents btnLaunch As GlassButton
    Private WithEvents btnUpdate As GlassButton
    Private WithEvents btnSettings As GlassButton
    Private WithEvents btnOpenDir As Label
    Private WithEvents btnClose As Label
    Private cmbVersion As ComboBox
    Private panelMain As GlassPanel
    Private lblFooter As LinkLabel
    Private _updateCheckStarted As Boolean
    Private _gameLogForm As GameLogForm

    Private dragging As Boolean
    Private dragOffset As Point

    Private Sub Form1_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Me.Text = BuildInfo.DisplayName
        Me.ClientSize = New Size(WindowWidth, WindowHeight)
        Me.FormBorderStyle = FormBorderStyle.None
        Me.StartPosition = FormStartPosition.Manual
        Me.AutoScaleMode = AutoScaleMode.None
        Me.Font = UiDraw.UIFont(9.0F)
        Me.BackColor = Color.FromArgb(34, 104, 160)
        Me.DoubleBuffered = True
        Me.KeyPreview = True

        SetRandomBackground()
        Try
            Me.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        Catch
        End Try
        LauncherApi.RestoreAccount()
        BuildUi()
        ScaleMainControls()
        UpdateFooter()
        ApplyRoundedRegion()
        CenterOnWorkingScreen()
        AddHandler Me.Shown, AddressOf Form1_Shown
    End Sub

    Private Sub ScaleMainControls()
        For Each control As Control In Me.Controls
            ScaleControlTree(control)
        Next
    End Sub

    Private Sub ScaleControlTree(control As Control)
        If control Is Nothing Then Return
        Dim oldFont As Font = control.Font
        If oldFont IsNot Nothing Then
            control.Font = New Font(oldFont.FontFamily, oldFont.Size * DesignScale,
                                    oldFont.Style, oldFont.Unit, oldFont.GdiCharSet, oldFont.GdiVerticalFont)
        End If
        control.Location = New Point(CInt(Math.Round(control.Left * DesignScale)),
                                     CInt(Math.Round(control.Top * DesignScale)))
        control.Size = New Size(CInt(Math.Round(control.Width * DesignScale)),
                                 CInt(Math.Round(control.Height * DesignScale)))
        For Each child As Control In control.Controls
            ScaleControlTree(child)
        Next
    End Sub

    Private Sub CenterOnWorkingScreen()
        Dim area As Rectangle = Screen.FromPoint(Cursor.Position).WorkingArea
        Dim targetWidth As Integer = Math.Min(WindowWidth, Math.Max(360, area.Width - 24))
        Dim targetHeight As Integer = Math.Min(WindowHeight, Math.Max(300, area.Height - 48))
        If targetWidth <> Width OrElse targetHeight <> Height Then
            ClientSize = New Size(targetWidth, targetHeight)
            ApplyRoundedRegion()
        End If
        Location = New Point(area.Left + (area.Width - Width) \ 2,
                             area.Top + (area.Height - Height) \ 2)
    End Sub

    Private Sub SetRandomBackground()
        ' 主界面优先使用嵌入 EXE 的两张 Minecraft 场景图，兼容旧版外部 Images 目录。
        Dim imageFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images")
        Dim images = {
            EmbeddedAssets.LoadImage(EmbeddedAssets.MainBackground1, Path.Combine(imageFolder, "bg1.jpg")),
            EmbeddedAssets.LoadImage(EmbeddedAssets.MainBackground2, Path.Combine(imageFolder, "bg2.jpg"))
        }.Where(Function(image) image IsNot Nothing).ToArray()
        If images.Length = 0 Then Return
        Me.BackgroundImage = images(New Random().Next(images.Length))
        Me.BackgroundImageLayout = ImageLayout.Stretch
    End Sub

    Private Sub BuildUi()
        btnClose = New Label With {
            .Text = "×",
            .Font = UiDraw.UIFont(13.0F, FontStyle.Bold),
            .ForeColor = Color.FromArgb(244, 249, 252),
            .BackColor = Color.Transparent,
            .TextAlign = ContentAlignment.MiddleCenter,
            .Location = New Point(682, 4),
            .Size = New Size(30, 28),
            .Cursor = Cursors.Hand,
            .UseMnemonic = False
        }
        btnClose.AccessibleRole = AccessibleRole.PushButton
        Me.Controls.Add(btnClose)
        AddHandler btnClose.MouseEnter, Sub(sender, e) btnClose.ForeColor = Color.FromArgb(255, 175, 160)
        AddHandler btnClose.MouseLeave, Sub(sender, e) btnClose.ForeColor = Color.FromArgb(244, 249, 252)

        panelMain = New GlassPanel With {
            .Location = New Point(424, 300),
            .Size = New Size(278, 136),
            .FillColor = Color.Transparent,
            .BorderColor = Color.Transparent,
            .CornerRadius = 5
        }
        Me.Controls.Add(panelMain)

        btnLaunch = New GlassButton With {
            .Text = "启动游戏",
            .Font = UiDraw.UIFont(14.5F, FontStyle.Bold),
            .ForeColor = Color.FromArgb(28, 39, 48),
            .FillColor = Color.FromArgb(255, 247, 250, 252),
            .HoverFillColor = Color.FromArgb(255, 255, 255, 255),
            .PressedFillColor = Color.FromArgb(255, 225, 234, 240),
            .BorderColor = Color.FromArgb(255, 130, 151, 166),
            .CornerRadius = 5,
            .Location = New Point(8, 7),
            .Size = New Size(148, 80)
        }
        panelMain.Controls.Add(btnLaunch)

        btnUpdate = New GlassButton With {
            .Text = "下载游戏",
            .Font = UiDraw.UIFont(7.5F),
            .ForeColor = Color.FromArgb(35, 48, 58),
            .FillColor = Color.FromArgb(255, 232, 240, 246),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 214, 226, 235),
            .BorderColor = Color.FromArgb(255, 126, 148, 164),
            .CornerRadius = 3,
            .Location = New Point(164, 7),
            .Size = New Size(105, 36)
        }
        panelMain.Controls.Add(btnUpdate)

        btnSettings = New GlassButton With {
            .Text = "设置",
            .Font = UiDraw.UIFont(7.5F),
            .ForeColor = Color.FromArgb(35, 48, 58),
            .FillColor = Color.FromArgb(255, 232, 240, 246),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 214, 226, 235),
            .BorderColor = Color.FromArgb(255, 126, 148, 164),
            .CornerRadius = 3,
            .Location = New Point(164, 49),
            .Size = New Size(105, 36)
        }
        panelMain.Controls.Add(btnSettings)

        cmbVersion = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(7.5F),
            .BackColor = Color.FromArgb(250, 252, 253),
            .ForeColor = Color.FromArgb(35, 48, 58),
            .Location = New Point(8, 94),
            .Size = New Size(178, 27)
        }
        panelMain.Controls.Add(cmbVersion)
        RefreshVersionList()
        btnOpenDir = New Label With {
            .Text = "打开目录",
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(30, 45, 57),
            .BackColor = Color.Transparent,
            .TextAlign = ContentAlignment.MiddleCenter,
            .Location = New Point(186, 91),
            .Size = New Size(84, 32),
            .Cursor = Cursors.Hand,
            .UseMnemonic = False
        }
        panelMain.Controls.Add(btnOpenDir)
        AddHandler btnOpenDir.MouseEnter, Sub(sender, e) btnOpenDir.ForeColor = Color.FromArgb(18, 96, 152)
        AddHandler btnOpenDir.MouseLeave, Sub(sender, e) btnOpenDir.ForeColor = Color.FromArgb(30, 45, 57)

        lblFooter = New LinkLabel With {
            .Text = BuildInfo.DisplayName,
            .ForeColor = Color.FromArgb(245, 250, 253),
            .LinkColor = Color.FromArgb(245, 250, 253),
            .ActiveLinkColor = Color.FromArgb(207, 232, 249),
            .VisitedLinkColor = Color.FromArgb(245, 250, 253),
            .LinkBehavior = LinkBehavior.HoverUnderline,
            .BackColor = Color.Transparent,
            .AutoSize = True,
            .Location = New Point(10, 432),
            .UseMnemonic = False,
            .Cursor = Cursors.Hand,
            .Font = UiDraw.UIFont(7.0F)
        }
        AddHandler lblFooter.LinkClicked, AddressOf FooterLinkClicked
        Me.Controls.Add(lblFooter)

        AddHandler Me.MouseDown, AddressOf StartDrag
        AddHandler Me.MouseMove, AddressOf MoveDrag
        AddHandler Me.MouseUp, AddressOf EndDrag
        AddHandler Me.KeyDown, Sub(sender, e)
                                    If e.KeyCode = Keys.Escape Then Close()
                                End Sub
    End Sub

    Private Sub ApplyRoundedRegion()
        Using path As GraphicsPath = UiDraw.RoundRect(New RectangleF(0, 0, Width, Height), 8)
            Region = New Region(path)
        End Using
    End Sub

    Private Sub StartDrag(sender As Object, e As MouseEventArgs)
        If e.Button = MouseButtons.Left Then
            dragging = True
            dragOffset = New Point(Cursor.Position.X - Left, Cursor.Position.Y - Top)
        End If
    End Sub

    Private Sub MoveDrag(sender As Object, e As MouseEventArgs)
        If dragging Then
            Location = New Point(Cursor.Position.X - dragOffset.X, Cursor.Position.Y - dragOffset.Y)
        End If
    End Sub

    Private Sub EndDrag(sender As Object, e As MouseEventArgs)
        dragging = False
    End Sub

    Private Sub btnClose_Click(sender As Object, e As EventArgs) Handles btnClose.Click
        Close()
    End Sub

    Private Sub btnLaunch_Click(sender As Object, e As EventArgs) Handles btnLaunch.Click
        If cmbVersion.SelectedItem Is Nothing Then
            MessageBox.Show(Me, "未找到已安装的 Minecraft 版本。请将版本放入 .minecraft\versions 后重试。",
                            "启动游戏", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        LaunchSelectedVersionAsync(cmbVersion.SelectedItem.ToString())
    End Sub

    Private Async Sub LaunchSelectedVersionAsync(versionId As String)
        Dim originalText As String = btnLaunch.Text
        Dim settings As LauncherSettings = LauncherApi.LoadSettings()
        Try
            btnLaunch.Enabled = False
            btnLaunch.Text = "启动中..."
            Cursor = Cursors.WaitCursor
            If settings.UseAccountLogin Then
                If Not Await EnsureLittleSkinLoginAsync() Then Return
            End If
            If settings.ShowGameLogOnLaunch Then ShowGameLogWindow()

            Dim progress As New Progress(Of String)(Sub(message) GameLogBus.Publish("[启动器] " & message))
            Await LauncherApi.Backend.LaunchAsync(versionId, progress)
        Catch ex As AuthenticationRequiredException
            GameLogBus.Publish("[启动器] 启动失败：" & ex.Message)
            MessageBox.Show(Me, ex.Message, "启动游戏", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Catch ex As Exception
            GameLogBus.Publish("[启动器] 启动失败：" & ex.Message)
            MessageBox.Show(Me, ex.Message, "启动游戏", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            Cursor = Cursors.Default
            If Not IsDisposed Then
                btnLaunch.Enabled = True
                btnLaunch.Text = originalText
                UpdateFooter()
            End If
        End Try
    End Sub

    Private Sub ShowGameLogWindow()
        If _gameLogForm Is Nothing OrElse _gameLogForm.IsDisposed Then
            GameLogBus.Clear()
            _gameLogForm = New GameLogForm()
            AddHandler _gameLogForm.FormClosed, Sub(sender, e) _gameLogForm = Nothing
            _gameLogForm.Show(Me)
            Return
        End If

        _gameLogForm.ClearLog()
        If _gameLogForm.Visible Then
            _gameLogForm.BringToFront()
        Else
            _gameLogForm.Show(Me)
        End If
    End Sub

    Private Async Function EnsureLittleSkinLoginAsync() As Task(Of Boolean)
        If LauncherApi.CurrentAccount Is Nothing Then LauncherApi.RestoreAccount()
        Dim account = LauncherApi.CurrentAccount
        If account IsNot Nothing AndAlso account.IsValid Then
            Try
                If Await LauncherApi.Auth.ValidateAsync(account) Then Return True
            Catch ex As LittleSkinException
                MessageBox.Show(Me, ex.Message & vbCrLf & "已保留本地登录信息，请检查网络后重试。",
                                "LittleSkin", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return False
            End Try

            Try
                Dim refreshed = Await LauncherApi.Auth.RefreshAsync(account)
                LauncherApi.SetAccount(refreshed)
                Return True
            Catch ex As LittleSkinException
                If ex.StatusCode = Net.HttpStatusCode.Unauthorized OrElse
                   ex.StatusCode = Net.HttpStatusCode.Forbidden Then
                    LauncherApi.SignOut()
                Else
                    MessageBox.Show(Me, ex.Message & vbCrLf & "已保留本地登录信息，请检查网络后重试。",
                                    "LittleSkin", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return False
                End If
            Catch ex As Exception
                MessageBox.Show(Me, "刷新 LittleSkin 登录状态失败：" & ex.Message, "LittleSkin",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return False
            End Try
        End If

        Using dialog As New LittleSkinLoginForm()
            Dim result = dialog.ShowDialog(Me)
            If result = DialogResult.OK Then UpdateFooter()
            Return result = DialogResult.OK
        End Using
    End Function

    Private Sub UpdateFooter()
        If lblFooter Is Nothing Then Return
        Dim settings = LauncherApi.LoadSettings()
        Dim account = LauncherApi.CurrentAccount
        If settings.UseAccountLogin Then
            SetFooterText(If(account IsNot Nothing,
                             BuildInfo.DisplayName & "  ·  LittleSkin: " & account.Name,
                             BuildInfo.DisplayName & "  ·  未登录"))
        Else
            SetFooterText(BuildInfo.DisplayName & "  ·  离线登录")
        End If
    End Sub

    Private Sub SetFooterText(value As String)
        If lblFooter Is Nothing Then Return
        lblFooter.Text = value
        If value.Length > 0 Then
            lblFooter.LinkArea = New LinkArea(0, value.Length)
        Else
            lblFooter.LinkArea = New LinkArea(0, 0)
        End If
    End Sub

    Private Sub FooterLinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs)
        Try
            Process.Start(New ProcessStartInfo(BuildInfo.RepositoryUrl) With {.UseShellExecute = True})
        Catch
        End Try
    End Sub

    Private Async Sub Form1_Shown(sender As Object, e As EventArgs)
        CenterOnWorkingScreen()
        If _updateCheckStarted Then Return
        _updateCheckStarted = True
        Await CheckForUpdatesOnStartupAsync()
    End Sub

    Private Async Function CheckForUpdatesOnStartupAsync() As Task
        Dim forceCheck As Boolean = String.Equals(
            System.Environment.GetEnvironmentVariable("MCL_FORCE_UPDATE_CHECK"), "1",
            StringComparison.OrdinalIgnoreCase)
        If Not BuildInfo.IsOfficialBuild AndAlso Not forceCheck Then Return
        Try
            Dim update As UpdateInfo = Await UpdateService.CheckForUpdateAsync()
            If update Is Nothing OrElse IsDisposed Then Return

            If update.FromFallback Then
                Using dlg As New UpdateSourceUnavailableForm(update)
                    dlg.ShowDialog(Me)
                End Using
                Return
            End If

            Dim versionText As String = If(String.IsNullOrWhiteSpace(update.TagName),
                                           "v" & update.Version.ToString(3), update.TagName)
            Dim message As String =
                "发现新版本 " & versionText & "（当前版本 v" & BuildInfo.Version & "）。" & vbCrLf & vbCrLf &
                "是否下载并安装更新？" & vbCrLf &
                "选择「否」只跳过本次更新，不会强制更新。"
            If MessageBox.Show(Me, message, "发现更新", MessageBoxButtons.YesNo,
                               MessageBoxIcon.Information) <> DialogResult.Yes Then Return

            Dim downloadedPath As String = ""
            Using dialog As New UpdateDownloadForm(update)
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                downloadedPath = dialog.DownloadedFilePath
            End Using
            If String.IsNullOrWhiteSpace(downloadedPath) Then Return

            If MessageBox.Show(Me, "更新包已下载，是否现在退出并安装？", "安装更新",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            UpdateService.StartInstaller(downloadedPath, Application.StartupPath, Application.ExecutablePath)
            Application.Exit()
        Catch ex As Exception
            MessageBox.Show(Me, "自动更新启动失败：" & ex.Message, "自动更新",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Function

    Private Sub RefreshVersionList()
        If cmbVersion Is Nothing Then Return
        Dim previous As String = TryCast(cmbVersion.SelectedItem, String)
        Try
            cmbVersion.BeginUpdate()
            cmbVersion.Items.Clear()
            For Each version In LauncherApi.Backend.GetVersions()
                cmbVersion.Items.Add(version)
            Next
        Catch ex As Exception
            MessageBox.Show(Me, "读取版本列表失败：" & ex.Message, "启动器",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Finally
            cmbVersion.EndUpdate()
        End Try

        If cmbVersion.Items.Count = 0 Then Return
        If Not String.IsNullOrWhiteSpace(previous) AndAlso cmbVersion.Items.Contains(previous) Then
            cmbVersion.SelectedItem = previous
        Else
            cmbVersion.SelectedIndex = 0
        End If
    End Sub

    Private Sub btnUpdate_Click(sender As Object, e As EventArgs) Handles btnUpdate.Click
        Using dlg As New UpdateForm()
            dlg.ShowDialog(Me)
        End Using
        RefreshVersionList()
    End Sub

    Private Sub btnSettings_Click(sender As Object, e As EventArgs) Handles btnSettings.Click
        Dim currentVersion As String = If(cmbVersion.SelectedItem IsNot Nothing, cmbVersion.SelectedItem.ToString(), "")
        Dim selectedVersion As String = ""
        Dim result As DialogResult
        Using dlg As New SettingsForm(currentVersion)
            result = dlg.ShowDialog(Me)
            selectedVersion = dlg.SelectedVersion
        End Using
        UpdateFooter()
        RefreshVersionList()
        If Not String.IsNullOrWhiteSpace(selectedVersion) AndAlso cmbVersion.Items.Contains(selectedVersion) Then
            ' 设置页保存时应用选中的版本；取消时仅当原版本已被重命名/移除才跟随新版本。
            If result = DialogResult.OK OrElse String.IsNullOrWhiteSpace(currentVersion) OrElse
               Not cmbVersion.Items.Contains(currentVersion) Then
                cmbVersion.SelectedItem = selectedVersion
            End If
        End If
    End Sub

    Private Sub btnOpenDir_Click(sender As Object, e As EventArgs) Handles btnOpenDir.Click
        If Directory.Exists(LauncherApi.MinecraftDirectory) Then
            Process.Start("explorer.exe", LauncherApi.MinecraftDirectory)
        Else
            MessageBox.Show("未找到 .minecraft 文件夹！" & vbCrLf & LauncherApi.MinecraftDirectory,
                            "打开目录", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
    End Sub
End Class
