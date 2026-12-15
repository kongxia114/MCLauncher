Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

Public Class SettingsForm
    Inherits LauncherDialog

    Private txtName As TextBox
    Private txtMemory As TextBox
    Private cmbJava As ComboBox
    Private btnScanJava As GlassButton
    Private txtMinecraftRoot As TextBox
    Private lblAccountStatus As Label
    Private chkUseAccount As CheckBox
    Private chkDebug As CheckBox
    Private chkShowGameLog As CheckBox
    Private rbAutoMemory As RadioButton
    Private rbManualMemory As RadioButton
    Private rbRandomSkin As RadioButton
    Private rbDefaultSkin As RadioButton
    Private rbSaveMinecraft As RadioButton
    Private rbSaveVersion As RadioButton
    Private chkAutoIsolation As CheckBox
    Private cmbGames As ComboBox
    Private btnSave As GlassButton
    Private ReadOnly _initialVersion As String
    Private _listedGameRoot As String = ""
    Private _scanningJava As Boolean

    Public ReadOnly Property SelectedVersion As String
        Get
            If cmbGames IsNot Nothing AndAlso cmbGames.SelectedItem IsNot Nothing Then
                Return cmbGames.SelectedItem.ToString()
            End If
            Return ""
        End Get
    End Property

    Public Sub New(Optional currentVersion As String = "")
        MyBase.New("游戏设置", New Size(875, 350))
        _initialVersion = If(currentVersion, "")
        LauncherApi.RestoreAccount()
        BuildUi()
        LoadCurrentSettings()
    End Sub

    Private Sub BuildUi()
        Dim groupColor As Color = Color.Transparent

        Dim grpLeft As New GroupBox With {
            .Text = "游戏设置",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(43, 61, 76),
            .BackColor = groupColor,
            .Location = New Point(18, 36),
            .Size = New Size(445, 244)
        }
        Controls.Add(grpLeft)

        AddLabel(grpLeft, "游戏名字", 15, 32)
        txtName = AddTextBox(grpLeft, "123", 80, 29, 120)
        chkUseAccount = AddCheck(grpLeft, "使用 LittleSkin 账号登录", 215, 27)
        AddHandler chkUseAccount.CheckedChanged, Sub(sender, e) UpdateAccountStatus()
        lblAccountStatus = New Label With {
            .Text = "离线登录（标准 UUID）",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(94, 111, 125),
            .BackColor = Color.Transparent,
            .Location = New Point(215, 53),
            .Size = New Size(210, 20),
            .AutoEllipsis = True
        }
        grpLeft.Controls.Add(lblAccountStatus)

        AddLabel(grpLeft, "最大内存", 15, 82)
        rbAutoMemory = AddRadio(grpLeft, "自动设置", 88, 79, True)
        rbManualMemory = AddRadio(grpLeft, "手动", 205, 79, False)
        txtMemory = AddTextBox(grpLeft, "1024", 276, 76, 62)
        AddLabel(grpLeft, "MB", 344, 82)

        AddLabel(grpLeft, "启动器皮肤", 15, 134)
        rbRandomSkin = AddRadio(grpLeft, "随机皮肤", 105, 131, True)
        rbDefaultSkin = AddRadio(grpLeft, "默认皮肤", 225, 131, False)

        AddLabel(grpLeft, "java路径", 15, 184)
        cmbJava = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(8.5F),
            .Location = New Point(80, 180),
            .Size = New Size(268, 25),
            .DropDownWidth = 520
        }
        cmbJava.Items.Add(JavaRuntimeLocator.CreateAutoOption())
        cmbJava.SelectedIndex = 0
        grpLeft.Controls.Add(cmbJava)
        btnScanJava = AddButton(grpLeft, "扫描", 355, 178, 68)
        AddHandler btnScanJava.Click, AddressOf ScanJavaClicked
        chkShowGameLog = AddCheck(grpLeft, "启动游戏时显示日志窗口", 15, 214)
        AddHandler Shown, Async Sub(sender, e)
                              Await ScanJavaAsync(SelectedJavaPath())
                          End Sub

        Dim grpRight As New GroupBox With {
            .Text = "游戏管理",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(43, 61, 76),
            .BackColor = groupColor,
            .Location = New Point(479, 36),
            .Size = New Size(378, 244)
        }
        Controls.Add(grpRight)

        AddLabel(grpRight, "游戏列表", 15, 30)
        cmbGames = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(80, 26),
            .Size = New Size(265, 25)
        }
        grpRight.Controls.Add(cmbGames)

        Dim dirLabel As New Label With {
            .Text = "游戏目录位置（Forge mods、材质包、存档的根目录）",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(48, 66, 80),
            .BackColor = Color.Transparent,
            .Location = New Point(15, 72)
        }
        grpRight.Controls.Add(dirLabel)

        txtMinecraftRoot = AddTextBox(grpRight, "", 15, 94, 280)
        Dim btnBrowseRoot As GlassButton = AddButton(grpRight, "浏览", 300, 92, 60)
        AddHandler btnBrowseRoot.Click, AddressOf BrowseMinecraftRoot

        rbSaveMinecraft = AddRadio(grpRight, "游戏数据保存在根目录（不隔离）", 28, 128, True)
        rbSaveVersion = AddRadio(grpRight, "按版本隔离保存到 versions\版本名\", 28, 154, False)
        chkAutoIsolation = AddCheck(grpRight, "自动识别版本隔离（默认开启）", 28, 184)
        chkAutoIsolation.Checked = True
        AddHandler chkAutoIsolation.CheckedChanged, Sub(sender, e) UpdateIsolationControls()
        Dim note As New Label With {
            .Text = "自动：有版本专属数据或加载器时隔离",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(74, 91, 106),
            .BackColor = Color.Transparent,
            .Location = New Point(15, 211),
            .Size = New Size(250, 18),
            .AutoEllipsis = True
        }
        grpRight.Controls.Add(note)

        Dim btnRename As GlassButton = AddButton(grpRight, "重命名", 282, 205, 74)
        AddHandler btnRename.Click, AddressOf RenameSelectedVersion

        chkDebug = AddCheck(Me, "调试模式", 18, 307)

        Dim btnFindJava As GlassButton = AddButton(Me, "查找java", 112, 300, 88)
        Dim btnOnlineTest As GlassButton = AddButton(Me, "LittleSkin 登录", 208, 300, 120)
        Dim btnDeleteAuth As GlassButton = AddButton(Me, "退出登录", 336, 300, 116)
        Dim btnDeleteGame As GlassButton = AddButton(Me, "删除选中游戏", 588, 300, 112)
        btnSave = AddButton(Me, "保存设置", 710, 300, 122, True)

        AddHandler btnFindJava.Click, AddressOf FindJava
        AddHandler btnOnlineTest.Click, AddressOf LoginLittleSkinAsync
        AddHandler btnDeleteAuth.Click, AddressOf SignOutLittleSkin
        AddHandler btnDeleteGame.Click, AddressOf DeleteSelectedGame
        AddHandler btnSave.Click, AddressOf SaveCurrentSettings
    End Sub

    Private Function AddLabel(parent As Control, text As String, x As Integer, y As Integer) As Label
        Dim label As New Label With {
            .Text = text,
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(45, 61, 75),
            .BackColor = Color.Transparent,
            .Location = New Point(x, y)
        }
        parent.Controls.Add(label)
        Return label
    End Function

    Private Function AddTextBox(parent As Control, text As String, x As Integer, y As Integer, width As Integer) As TextBox
        Dim box As New TextBox With {
            .Text = text,
            .Font = UiDraw.UIFont(8.5F),
            .Location = New Point(x, y),
            .Size = New Size(width, 24),
            .BorderStyle = BorderStyle.FixedSingle
        }
        parent.Controls.Add(box)
        Return box
    End Function

    Private Function AddRadio(parent As Control, text As String, x As Integer, y As Integer, selected As Boolean) As RadioButton
        Dim radio As New RadioButton With {
            .Text = text,
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(42, 58, 72),
            .BackColor = Color.Transparent,
            .Location = New Point(x, y),
            .Checked = selected
        }
        parent.Controls.Add(radio)
        Return radio
    End Function

    Private Function AddCheck(parent As Control, text As String, x As Integer, y As Integer) As CheckBox
        Dim check As New CheckBox With {
            .Text = text,
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(42, 58, 72),
            .BackColor = Color.Transparent,
            .Location = New Point(x, y)
        }
        parent.Controls.Add(check)
        Return check
    End Function

    Private Function AddButton(parent As Control, text As String, x As Integer, y As Integer, width As Integer,
                               Optional accent As Boolean = False) As GlassButton
        Dim button As New GlassButton With {
            .Text = text,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(34, 50, 64),
            .Location = New Point(x, y),
            .Size = New Size(width, 32),
            .FillColor = If(accent, Color.FromArgb(255, 247, 250, 252), Color.FromArgb(255, 228, 236, 243)),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 213, 226, 235),
            .BorderColor = Color.FromArgb(255, 149, 169, 184),
            .CornerRadius = 4
        }
        parent.Controls.Add(button)
        Return button
    End Function

    Private Sub LoadCurrentSettings()
        Dim s As LauncherSettings = LauncherApi.LoadSettings()
        txtName.Text = s.GameName
        Dim rootPath As String = LauncherPaths.ResolveMinecraftDirectory(s.MinecraftRoot)
        txtMinecraftRoot.Text = rootPath
        RefreshGamesList(rootPath, _initialVersion)
        txtMemory.Text = s.MemoryMb.ToString()
        InitializeJavaSelection(s.JavaPath)
        chkDebug.Checked = s.DebugMode
        chkShowGameLog.Checked = s.ShowGameLogOnLaunch
        chkUseAccount.Checked = s.UseAccountLogin
        rbAutoMemory.Checked = s.AutoMemory
        rbManualMemory.Checked = Not s.AutoMemory
        rbRandomSkin.Checked = s.RandomSkin
        rbDefaultSkin.Checked = Not s.RandomSkin
        rbSaveMinecraft.Checked = Not s.SaveToVersion
        rbSaveVersion.Checked = s.SaveToVersion
        chkAutoIsolation.Checked = s.AutoVersionIsolation
        UpdateIsolationControls()
        UpdateAccountStatus()
    End Sub

    Private Sub UpdateIsolationControls()
        If chkAutoIsolation Is Nothing Then Return
        Dim autoMode As Boolean = chkAutoIsolation.Checked
        If rbSaveMinecraft IsNot Nothing Then rbSaveMinecraft.Enabled = Not autoMode
        If rbSaveVersion IsNot Nothing Then rbSaveVersion.Enabled = Not autoMode
    End Sub

    Private Sub RefreshGamesList(rootPath As String, Optional preferredVersion As String = Nothing)
        If cmbGames Is Nothing Then Return
        _listedGameRoot = rootPath
        If String.IsNullOrWhiteSpace(preferredVersion) Then preferredVersion = SelectedVersion
        Dim games = MinecraftGameLauncher.GetInstalledVersions(rootPath)
        cmbGames.BeginUpdate()
        Try
            cmbGames.Items.Clear()
            For Each version In games
                cmbGames.Items.Add(version)
            Next
        Finally
            cmbGames.EndUpdate()
        End Try
        If cmbGames.Items.Count = 0 Then Return
        If Not String.IsNullOrWhiteSpace(preferredVersion) AndAlso cmbGames.Items.Contains(preferredVersion) Then
            cmbGames.SelectedItem = preferredVersion
        Else
            cmbGames.SelectedIndex = 0
        End If
    End Sub

    Private Sub BrowseMinecraftRoot(sender As Object, e As EventArgs)
        Using dialog As New FolderBrowserDialog()
            dialog.Description = "选择包含 versions、libraries、assets 的 Minecraft 游戏目录"
            dialog.UseDescriptionForTitle = True
            Dim currentPath As String = txtMinecraftRoot.Text.Trim()
            If Directory.Exists(currentPath) Then
                dialog.SelectedPath = currentPath
            Else
                dialog.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            End If
            If dialog.ShowDialog(Me) = DialogResult.OK Then
                txtMinecraftRoot.Text = dialog.SelectedPath
                RefreshGamesList(dialog.SelectedPath, SelectedVersion)
            End If
        End Using
    End Sub

    Private Sub InitializeJavaSelection(path As String)
        If cmbJava Is Nothing Then Return
        cmbJava.BeginUpdate()
        Try
            cmbJava.Items.Clear()
            cmbJava.Items.Add(JavaRuntimeLocator.CreateAutoOption())
            If Not String.IsNullOrWhiteSpace(path) AndAlso File.Exists(path) Then
                Dim selected As New JavaRuntimeCandidate With {.Path = path, .DisplayText = path}
                cmbJava.Items.Add(selected)
                cmbJava.SelectedItem = selected
            Else
                cmbJava.SelectedIndex = 0
            End If
        Finally
            cmbJava.EndUpdate()
        End Try
    End Sub

    Private Function SelectedJavaPath() As String
        Dim selected = TryCast(cmbJava.SelectedItem, JavaRuntimeCandidate)
        If selected Is Nothing Then Return ""
        Return selected.Path
    End Function

    Private Async Function ScanJavaAsync(preservePath As String) As Task
        If _scanningJava OrElse cmbJava Is Nothing Then Return
        _scanningJava = True
        btnScanJava.Enabled = False
        Try
            Dim candidates = Await JavaRuntimeLocator.ScanAsync(preservePath)
            cmbJava.BeginUpdate()
            Try
                cmbJava.Items.Clear()
                cmbJava.Items.Add(JavaRuntimeLocator.CreateAutoOption())
                For Each candidate In candidates
                    cmbJava.Items.Add(candidate)
                Next
                If Not String.IsNullOrWhiteSpace(preservePath) AndAlso File.Exists(preservePath) AndAlso
                   Not candidates.Any(Function(item) String.Equals(item.Path, preservePath, StringComparison.OrdinalIgnoreCase)) Then
                    cmbJava.Items.Add(New JavaRuntimeCandidate With {.Path = preservePath, .DisplayText = preservePath})
                End If

                Dim selected As JavaRuntimeCandidate = Nothing
                If Not String.IsNullOrWhiteSpace(preservePath) Then
                    selected = cmbJava.Items.Cast(Of JavaRuntimeCandidate)().
                        FirstOrDefault(Function(item) String.Equals(item.Path, preservePath, StringComparison.OrdinalIgnoreCase))
                End If
                If selected IsNot Nothing Then
                    cmbJava.SelectedItem = selected
                Else
                    cmbJava.SelectedIndex = 0
                End If
            Finally
                cmbJava.EndUpdate()
            End Try
        Catch
        Finally
            btnScanJava.Enabled = True
            _scanningJava = False
        End Try
    End Function

    Private Async Sub ScanJavaClicked(sender As Object, e As EventArgs)
        Await ScanJavaAsync(SelectedJavaPath())
    End Sub

    Private Sub RenameSelectedVersion(sender As Object, e As EventArgs)
        If cmbGames.SelectedItem Is Nothing Then
            MessageBox.Show(Me, "请先在游戏列表中选择一个版本。", "重命名版本",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        If LauncherApi.HasRunningGame() Then
            MessageBox.Show(Me, "Minecraft 正在运行，请先退出游戏再重命名版本。", "重命名版本",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Dim oldId As String = cmbGames.SelectedItem.ToString()
        Dim rootPath As String = _listedGameRoot
        If String.IsNullOrWhiteSpace(rootPath) Then rootPath = txtMinecraftRoot.Text.Trim()
        If Not Directory.Exists(Path.Combine(rootPath, "versions")) Then
            MessageBox.Show(Me, "当前游戏目录下没有 versions 文件夹。", "重命名版本",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Using dialog As New RenameVersionDialog(oldId, rootPath)
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                Dim result = VersionManager.RenameVersion(rootPath, oldId, dialog.NewVersionName)
                Dim referenceText As String = If(result.UpdatedReferenceFiles.Count > 0,
                                                 vbCrLf & "同时更新了 " & result.UpdatedReferenceFiles.Count & " 个版本的继承引用。", "")
                MessageBox.Show(Me, "版本已重命名为「" & result.NewId & "」。" & referenceText,
                                "重命名版本", MessageBoxButtons.OK, MessageBoxIcon.Information)
                RefreshGamesList(rootPath, result.NewId)
            Catch ex As Exception
                MessageBox.Show(Me, "重命名失败：" & ex.Message, "重命名版本",
                                MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub

    Private Async Sub FindJava(sender As Object, e As EventArgs)
        Await ScanJavaAsync(SelectedJavaPath())
    End Sub

    Private Sub LoginLittleSkinAsync(sender As Object, e As EventArgs)
        Using dialog As New LittleSkinLoginForm()
            If dialog.ShowDialog(Me) = DialogResult.OK Then
                chkUseAccount.Checked = True
                UpdateAccountStatus()
            End If
        End Using
    End Sub

    Private Sub SignOutLittleSkin(sender As Object, e As EventArgs)
        If LauncherApi.CurrentAccount Is Nothing Then
            MessageBox.Show(Me, "当前没有登录 LittleSkin 账号。", "退出登录",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        If MessageBox.Show(Me, "退出后下次启动游戏需要重新登录。确定退出吗？", "退出登录",
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        LauncherApi.SignOut()
        UpdateAccountStatus()
    End Sub

    Private Sub UpdateAccountStatus()
        Dim useAccountLogin As Boolean = chkUseAccount IsNot Nothing AndAlso chkUseAccount.Checked
        If txtName IsNot Nothing Then txtName.ReadOnly = useAccountLogin
        If Not useAccountLogin Then
            lblAccountStatus.Text = "离线登录（标准 UUID）"
            lblAccountStatus.ForeColor = Color.FromArgb(44, 92, 125)
            Return
        End If
        Dim account = LauncherApi.CurrentAccount
        If account Is Nothing Then
            lblAccountStatus.Text = "未登录"
            lblAccountStatus.ForeColor = Color.FromArgb(148, 81, 73)
        Else
            lblAccountStatus.Text = account.Name
            lblAccountStatus.ForeColor = Color.FromArgb(35, 95, 68)
            If txtName IsNot Nothing Then txtName.Text = account.Name
        End If
    End Sub

    Private Sub DeleteSelectedGame(sender As Object, e As EventArgs)
        If cmbGames.SelectedItem Is Nothing Then Return
        Dim answer = MessageBox.Show(Me, "确定删除选中的游戏「" & cmbGames.SelectedItem.ToString() & "」吗？",
                                     "删除选中游戏", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
        If answer = DialogResult.Yes Then
            MessageBox.Show(Me, "删除接口已预留，后续接入游戏配置管理。", "删除选中游戏",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)
        End If
    End Sub

    Private Sub SaveCurrentSettings(sender As Object, e As EventArgs)
        Dim useAccountLogin As Boolean = chkUseAccount.Checked
        Dim account As LittleSkinAccount = Nothing
        If useAccountLogin Then
            account = LauncherApi.CurrentAccount
            If account Is Nothing OrElse Not account.IsValid Then
                MessageBox.Show(Me, "已勾选使用 LittleSkin 账号登录，请先登录 LittleSkin 账号，或取消勾选后再保存。",
                                "保存设置", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
        End If
        If Not useAccountLogin AndAlso String.IsNullOrWhiteSpace(txtName.Text) Then
            MessageBox.Show(Me, "游戏名字不能为空。", "保存设置", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            txtName.Focus()
            Return
        End If

        Dim memory As Integer
        If Not Integer.TryParse(txtMemory.Text.Trim(), memory) OrElse memory < 512 OrElse memory > 65536 Then
            MessageBox.Show(Me, "最大内存请输入 512 - 65536 之间的整数（MB）。", "保存设置",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            txtMemory.Focus()
            Return
        End If

        If String.IsNullOrWhiteSpace(txtMinecraftRoot.Text) Then
            MessageBox.Show(Me, "请选择 Minecraft 游戏目录。", "保存设置",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            txtMinecraftRoot.Focus()
            Return
        End If
        Dim rootPath As String
        Try
            rootPath = Path.GetFullPath(txtMinecraftRoot.Text.Trim())
        Catch
            MessageBox.Show(Me, "游戏目录路径无效，请重新选择。", "保存设置",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            txtMinecraftRoot.Focus()
            Return
        End Try
        If Not Directory.Exists(rootPath) Then
            MessageBox.Show(Me, "游戏目录不存在，请重新选择。", "保存设置",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            txtMinecraftRoot.Focus()
            Return
        End If
        If Not Directory.Exists(Path.Combine(rootPath, "versions")) Then
            If MessageBox.Show(Me, "该目录下没有 versions 文件夹，版本列表可能为空。仍要保存吗？",
                               "保存设置", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then
                Return
            End If
        End If
        If Not String.Equals(_listedGameRoot, rootPath, StringComparison.OrdinalIgnoreCase) Then
            RefreshGamesList(rootPath, SelectedVersion)
        End If

        Dim s As New LauncherSettings With {
            .GameName = If(useAccountLogin, account.Name, txtName.Text.Trim()),
            .MinecraftRoot = rootPath,
            .OnlineLogin = LauncherApi.CurrentAccount IsNot Nothing,
            .UseAccountLogin = useAccountLogin,
            .AutoMemory = rbAutoMemory.Checked,
            .MemoryMb = memory,
            .RandomSkin = rbRandomSkin.Checked,
            .JavaPath = SelectedJavaPath(),
            .SaveToVersion = rbSaveVersion.Checked,
            .AutoVersionIsolation = chkAutoIsolation.Checked,
            .ShowGameLogOnLaunch = chkShowGameLog.Checked,
            .DebugMode = chkDebug.Checked
        }
        If LauncherApi.SaveSettings(s) Then
            DialogResult = DialogResult.OK
            Close()
        End If
    End Sub
End Class
