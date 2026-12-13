Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Public Class VersionInstallForm
    Inherits LauncherDialog

    Private ReadOnly mcVersion As String
    Private ReadOnly versionJsonUrl As String
    Private ReadOnly loaderRows As New Dictionary(Of String, ListViewItem)(StringComparer.Ordinal)
    Private ReadOnly catalogs As New Dictionary(Of String, LoaderCatalogInfo)(StringComparer.Ordinal)
    Private txtName As TextBox
    Private lblPath As Label
    Private lvLoaders As ListView
    Private cmbLoaderVersion As ComboBox
    Private lblLoaderVersionLabel As Label
    Private lblLoaderNote As Label
    Private lblStatus As Label
    Private progress As ProgressBar
    Private btnInstall As GlassButton
    Private btnCancel As GlassButton
    Private loadingCatalogs As Boolean
    Private installing As Boolean
    Private autoTargetName As String
    Private updatingName As Boolean
    Private nameEdited As Boolean

    Public Sub New(mcVersion As String, versionJsonUrl As String)
        MyBase.New("安装 Minecraft 版本", New Size(760, 540))
        Me.mcVersion = mcVersion
        Me.versionJsonUrl = versionJsonUrl
        autoTargetName = mcVersion
        Opacity = 0.95
        BuildUi()
        AddHandler Shown, AddressOf FormShown
    End Sub

    Private Sub BuildUi()
        Dim title As New Label With {
            .Text = "安装 Minecraft " & mcVersion,
            .AutoSize = True,
            .Font = UiDraw.UIFont(13.0F, FontStyle.Bold),
            .ForeColor = Color.FromArgb(35, 53, 69),
            .BackColor = Color.Transparent,
            .Location = New Point(24, 40)
        }
        Controls.Add(title)

        Dim subtitle As New Label With {
            .Text = "选择加载器后安装；原版、Fabric、Quilt、Forge、NeoForge 可下载。",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(75, 93, 108),
            .BackColor = Color.Transparent,
            .Location = New Point(24, 66)
        }
        Controls.Add(subtitle)

        Dim nameLabel As New Label With {
            .Text = "安装名称",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(54, 71, 86),
            .BackColor = Color.Transparent,
            .Location = New Point(24, 94)
        }
        Controls.Add(nameLabel)

        txtName = New TextBox With {
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(96, 90),
            .Size = New Size(320, 25),
            .Text = autoTargetName
        }
        AddHandler txtName.TextChanged, AddressOf NameChanged
        Controls.Add(txtName)

        lblPath = New Label With {
            .Text = "",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(80, 98, 113),
            .BackColor = Color.Transparent,
            .Location = New Point(96, 119),
            .Size = New Size(640, 20),
            .AutoEllipsis = True
        }
        Controls.Add(lblPath)

        Dim loaderLabel As New Label With {
            .Text = "加载器",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(54, 71, 86),
            .BackColor = Color.Transparent,
            .Location = New Point(24, 148)
        }
        Controls.Add(loaderLabel)

        lvLoaders = New ListView With {
            .View = View.Details,
            .FullRowSelect = True,
            .MultiSelect = False,
            .HideSelection = False,
            .HeaderStyle = ColumnHeaderStyle.Nonclickable,
            .Font = UiDraw.UIFont(8.8F),
            .Location = New Point(24, 170),
            .Size = New Size(712, 202),
            .BorderStyle = BorderStyle.FixedSingle,
            .BackColor = Color.FromArgb(250, 252, 253),
            .ForeColor = Color.FromArgb(44, 58, 70)
        }
        lvLoaders.Columns.Add("加载器", 160)
        lvLoaders.Columns.Add("版本数", 95)
        lvLoaders.Columns.Add("最新版本", 220)
        lvLoaders.Columns.Add("状态", 210)
        AddHandler lvLoaders.SelectedIndexChanged, AddressOf LoaderSelectionChanged
        Controls.Add(lvLoaders)
        AddLoaderRow("", "官方原版", "1", "-", "可直接安装")
        For Each definition In {
            ("forge", "Forge"), ("neoforge", "NeoForge"), ("fabric", "Fabric"),
            ("quilt", "Quilt"), ("optifine", "OptiFine")
        }
            AddLoaderRow(definition.Item1, definition.Item2, "获取中...", "-", "正在获取")
        Next

        Dim versionLabel As New Label With {
            .Text = "加载器版本",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(54, 71, 86),
            .BackColor = Color.Transparent,
            .Location = New Point(24, 386)
        }
        lblLoaderVersionLabel = versionLabel
        Controls.Add(versionLabel)

        cmbLoaderVersion = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(8.8F),
            .Location = New Point(112, 382),
            .Size = New Size(260, 25),
            .Enabled = False
        }
        AddHandler cmbLoaderVersion.SelectedIndexChanged, AddressOf LoaderVersionChanged
        Controls.Add(cmbLoaderVersion)

        Dim note As New Label With {
            .Text = "Fabric / Quilt 自动补装 Fabric API · OptiFine 官方安装器",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(84, 102, 117),
            .BackColor = Color.Transparent,
            .Location = New Point(390, 387)
        }
        lblLoaderNote = note
        Controls.Add(note)

        lblStatus = New Label With {
            .Text = "正在获取加载器版本...",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(73, 92, 108),
            .BackColor = Color.Transparent,
            .Location = New Point(24, 418),
            .Size = New Size(712, 36),
            .AutoEllipsis = True
        }
        Controls.Add(lblStatus)

        progress = New ProgressBar With {
            .Style = ProgressBarStyle.Marquee,
            .MarqueeAnimationSpeed = 25,
            .Location = New Point(24, 458),
            .Size = New Size(712, 12),
            .Visible = False
        }
        Controls.Add(progress)

        btnCancel = MakeButton("取消", 532, 492, 96)
        AddHandler btnCancel.Click, Sub(sender, e) Close()
        btnInstall = MakeButton("开始安装", 636, 492, 100)
        btnInstall.FillColor = Color.FromArgb(255, 213, 234, 219)
        btnInstall.HoverFillColor = Color.FromArgb(255, 225, 242, 231)
        btnInstall.PressedFillColor = Color.FromArgb(255, 190, 219, 201)
        btnInstall.BorderColor = Color.FromArgb(255, 112, 151, 124)
        AddHandler btnInstall.Click, AddressOf InstallClicked

        UpdatePath()
        SelectLoaderRow("")
    End Sub

    Private Sub AddLoaderRow(key As String, name As String, count As String, latest As String, status As String)
        Dim item As New ListViewItem(name)
        item.SubItems.Add(count)
        item.SubItems.Add(latest)
        item.SubItems.Add(status)
        item.Tag = key
        lvLoaders.Items.Add(item)
        loaderRows(key) = item
    End Sub

    Private Function MakeButton(text As String, x As Integer, y As Integer, width As Integer) As GlassButton
        Dim button As New GlassButton With {
            .Text = text,
            .Font = UiDraw.UIFont(8.8F),
            .ForeColor = Color.FromArgb(33, 50, 64),
            .Location = New Point(x, y),
            .Size = New Size(width, 30),
            .FillColor = Color.FromArgb(255, 240, 247, 251),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 214, 226, 235),
            .BorderColor = Color.FromArgb(255, 149, 169, 184),
            .CornerRadius = 4
        }
        Controls.Add(button)
        Return button
    End Function

    Private Async Sub FormShown(sender As Object, e As EventArgs)
        loadingCatalogs = True
        Dim result = Await LoaderCatalogService.LoadAllAsync(mcVersion)
        If IsDisposed Then Return
        For Each catalog In result
            Dim row = loaderRows(catalog.Key)
            If row Is Nothing Then Continue For
            If Not String.IsNullOrWhiteSpace(catalog.ErrorMessage) OrElse catalog.Versions.Count = 0 Then
                lvLoaders.Items.Remove(row)
                loaderRows.Remove(catalog.Key)
                Continue For
            End If
            catalogs(catalog.Key) = catalog
            row.SubItems(1).Text = catalog.Versions.Count.ToString()
            row.SubItems(2).Text = If(catalog.Latest Is Nothing, "-", catalog.Latest.Version)
            If catalog.Key = "forge" OrElse catalog.Key = "fabric" OrElse catalog.Key = "quilt" OrElse catalog.Key = "optifine" Then
                row.SubItems(3).Text = "可安装"
            ElseIf catalog.Key = "neoforge" Then
                row.SubItems(3).Text = If(mcVersion = "1.20.1", "1.20.1 暂不支持", "可安装")
            Else
                row.SubItems(3).Text = "后续接入"
            End If
        Next
        loadingCatalogs = False
        ApplyCompactLayout()
        If lvLoaders.SelectedItems.Count = 0 Then SelectLoaderRow("")
        LoaderSelectionChanged(Nothing, EventArgs.Empty)
    End Sub

    Private Sub ApplyCompactLayout()
        If lvLoaders Is Nothing OrElse lblLoaderVersionLabel Is Nothing Then Return
        Dim visibleRows As Integer = Math.Max(1, lvLoaders.Items.Count)
        lvLoaders.Height = Math.Min(202, 26 + visibleRows * 26 + 6)
        Dim versionY As Integer = lvLoaders.Bottom + 14
        lblLoaderVersionLabel.Top = versionY + 4
        cmbLoaderVersion.Top = versionY
        lblLoaderNote.Top = versionY + 5
        lblStatus.Top = versionY + 32
        progress.Top = versionY + 73
        btnCancel.Top = versionY + 108
        btnInstall.Top = versionY + 108
        Height = btnInstall.Bottom + 18
    End Sub

    Private Shared Function ShortError(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return "未知错误"
        If value.Length > 28 Then Return value.Substring(0, 28) & "..."
        Return value
    End Function

    Private Sub SelectLoaderRow(key As String)
        Dim row = loaderRows(key)
        If row Is Nothing Then Return
        row.Selected = True
        row.Focused = True
        lvLoaders.Select()
    End Sub

    Private Sub LoaderSelectionChanged(sender As Object, e As EventArgs)
        If installing OrElse lvLoaders.SelectedItems.Count = 0 Then Return
        Dim key As String = TryCast(lvLoaders.SelectedItems(0).Tag, String)
        cmbLoaderVersion.Items.Clear()
        cmbLoaderVersion.Enabled = False
        btnInstall.Enabled = False

        If key.Length = 0 Then
            lblStatus.Text = "将直接安装官方原版。"
            btnInstall.Enabled = True
            ApplySuggestedName()
            UpdatePath()
            Return
        End If

        If loadingCatalogs Then
            lblStatus.Text = "正在获取 " & lvLoaders.SelectedItems(0).Text & " 版本..."
            Return
        End If

        Dim catalog As LoaderCatalogInfo = Nothing
        If Not catalogs.TryGetValue(key, catalog) OrElse catalog Is Nothing Then
            lblStatus.Text = "加载器数据不可用。"
            Return
        End If
        If Not String.IsNullOrWhiteSpace(catalog.ErrorMessage) Then
            lblStatus.Text = catalog.Name & " 版本获取失败：" & catalog.ErrorMessage
            Return
        End If
        If catalog.Versions.Count = 0 Then
            lblStatus.Text = "当前 Minecraft 版本没有可用的 " & catalog.Name & " 版本。"
            Return
        End If

        For Each version In catalog.Versions
            cmbLoaderVersion.Items.Add(version.Version)
        Next
        cmbLoaderVersion.SelectedIndex = 0
        cmbLoaderVersion.Enabled = True
        If key = "forge" OrElse key = "neoforge" Then
            If key = "neoforge" AndAlso mcVersion = "1.20.1" Then
                btnInstall.Enabled = False
                lblStatus.Text = "NeoForge 1.20.1 的客户端安装器暂未接入，请先使用 Forge。"
            Else
                btnInstall.Enabled = True
                lblStatus.Text = catalog.Name & " 将调用官方安装器；版本目录由安装器创建，首次安装可能较慢。"
            End If
        ElseIf key = "fabric" OrElse key = "quilt" Then
            btnInstall.Enabled = True
            lblStatus.Text = "选择版本后开始安装；会自动下载匹配的 Fabric API。"
        ElseIf key = "optifine" Then
            btnInstall.Enabled = True
            lblStatus.Text = "将调用 OptiFine 官方安装器；安装器会自动创建版本目录。"
        Else
            lblStatus.Text = catalog.Name & " 安装器尚未接入，当前版本可查看但暂不能安装。"
        End If
        nameEdited = False
        ApplySuggestedName()
        UpdatePath()
    End Sub

    Private Sub LoaderVersionChanged(sender As Object, e As EventArgs)
        If installing Then Return
        If cmbLoaderVersion.SelectedItem Is Nothing Then Return
        ApplySuggestedName()
        UpdatePath()
    End Sub

    Private Sub ApplySuggestedName()
        If nameEdited Then Return
        Dim key As String = If(lvLoaders.SelectedItems.Count = 0, "", TryCast(lvLoaders.SelectedItems(0).Tag, String))
        Dim suggested As String
        If key.Length = 0 Then
            suggested = mcVersion
        Else
            Dim loaderName As String = lvLoaders.SelectedItems(0).Text
            Dim version As String = If(cmbLoaderVersion.SelectedItem Is Nothing, "", cmbLoaderVersion.SelectedItem.ToString())
            suggested = mcVersion & "-" & loaderName
            If version.Length > 0 Then suggested &= "_" & version
        End If
        updatingName = True
        Try
            autoTargetName = suggested
            txtName.Text = suggested
        Finally
            updatingName = False
        End Try
    End Sub

    Private Sub NameChanged(sender As Object, e As EventArgs)
        If Not updatingName Then nameEdited = True
        UpdatePath()
    End Sub

    Private Sub UpdatePath()
        If lblPath Is Nothing Then Return
        Dim name As String = If(txtName Is Nothing, "", txtName.Text.Trim())
        Dim key As String = If(lvLoaders Is Nothing OrElse lvLoaders.SelectedItems.Count = 0,
                               "", TryCast(lvLoaders.SelectedItems(0).Tag, String))
        If key = "forge" OrElse key = "neoforge" OrElse key = "optifine" Then
            lblPath.Text = "安装目录：" & LauncherApi.MinecraftDirectory & "（安装器自动创建版本目录）"
        ElseIf name.Length = 0 Then
            lblPath.Text = "安装目录：请填写安装名称"
        Else
            lblPath.Text = "安装目录：" & Path.Combine(LauncherApi.MinecraftDirectory, "versions", name)
        End If
    End Sub

    Private Async Sub InstallClicked(sender As Object, e As EventArgs)
        If installing Then Return
        Dim name As String = txtName.Text.Trim()
        If lvLoaders.SelectedItems.Count = 0 Then
            lblStatus.Text = "请选择加载器。"
            Return
        End If
        Dim key As String = TryCast(lvLoaders.SelectedItems(0).Tag, String)
        Dim installerBased As Boolean = key = "forge" OrElse key = "neoforge" OrElse key = "optifine"
        If Not installerBased Then
            If String.IsNullOrWhiteSpace(name) Then
                lblStatus.Text = "请填写安装名称。"
                Return
            End If
            If name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 Then
                lblStatus.Text = "安装名称含有不能用于文件夹的字符。"
                Return
            End If
        End If
        Dim loaderVersion As String = ""
        If key.Length > 0 Then
            If cmbLoaderVersion.SelectedItem Is Nothing Then
                lblStatus.Text = "请选择加载器版本。"
                Return
            End If
            loaderVersion = cmbLoaderVersion.SelectedItem.ToString()
        End If

        Dim optifineType As String = ""
        Dim optifinePatch As String = ""
        If key = "optifine" Then
            Dim catalog As LoaderCatalogInfo = Nothing
            If catalogs.TryGetValue(key, catalog) AndAlso catalog IsNot Nothing Then
                Dim selected = catalog.Versions.FirstOrDefault(
                    Function(item) String.Equals(item.Version, loaderVersion, StringComparison.OrdinalIgnoreCase))
                If selected IsNot Nothing Then
                    optifineType = selected.Type
                    optifinePatch = selected.Patch
                End If
            End If
            If String.IsNullOrWhiteSpace(optifineType) OrElse String.IsNullOrWhiteSpace(optifinePatch) Then
                lblStatus.Text = "OptiFine 版本数据不完整，请重新加载。"
                Return
            End If
        End If

        Dim versionFile As String = Path.Combine(LauncherApi.MinecraftDirectory, "versions", name, name & ".json")
        If Not installerBased AndAlso File.Exists(versionFile) Then
            If MessageBox.Show(Me, "该版本目录已存在，是否覆盖安装？" & vbCrLf & versionFile, "安装版本",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        End If

        installing = True
        SetBusy(True)
        lblStatus.Text = "准备安装..."
        Try
            Dim reporter As New Progress(Of String)(Sub(text)
                                                        If Not IsDisposed Then lblStatus.Text = text
                                                    End Sub)
            Dim result = Await VersionInstallService.InstallAsync(mcVersion, versionJsonUrl, key, loaderVersion,
                                                                  name, reporter, CancellationToken.None,
                                                                  optifineType, optifinePatch)
            If result.Success Then
                MessageBox.Show(Me, result.Message, "安装完成", MessageBoxButtons.OK, MessageBoxIcon.Information)
                DialogResult = DialogResult.OK
                Close()
            Else
                lblStatus.Text = "安装失败：" & result.Message
            End If
        Catch ex As Exception
            lblStatus.Text = "安装失败：" & ex.Message
        Finally
            If Not IsDisposed Then
                installing = False
                SetBusy(False)
            End If
        End Try
    End Sub

    Private Sub SetBusy(busy As Boolean)
        progress.Visible = busy
        btnInstall.Enabled = Not busy
        btnCancel.Enabled = Not busy
        lvLoaders.Enabled = Not busy
        cmbLoaderVersion.Enabled = Not busy AndAlso lvLoaders.SelectedItems.Count > 0 AndAlso
                                   lvLoaders.SelectedItems(0).Tag IsNot Nothing AndAlso
                                   TryCast(lvLoaders.SelectedItems(0).Tag, String).Length > 0
    End Sub
End Class
