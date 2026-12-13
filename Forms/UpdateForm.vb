Imports System.Collections.Generic
Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Text.Json
Imports System.Threading.Tasks
Imports System.Windows.Forms

Public Class UpdateForm
    Inherits LauncherDialog

    Private Const MojangManifestUrl As String = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"
    Private Const BmclManifestUrl As String = "https://bmclapi2.bangbang93.com/mc/game/version_manifest.json"

    Private lstVersions As ListView
    Private lvCategories As ListView
    Private lblLoading As Label
    Private lblPageTitle As Label
    Private lblSourceStatus As Label
    Private btnRefresh As GlassButton
    Private cmbVersionType As ComboBox
    Private txtModrinthSearch As TextBox
    Private btnModrinthSearch As GlassButton
    Private btnDownloadSelected As GlassButton
    Private lstModrinth As ListView
    Private lblModrinthStatus As Label
    Private btnDetailBack As GlassButton
    Private lblDetailDescription As Label
    Private lblDetailGameVersion As Label
    Private lblDetailLoader As Label
    Private cmbDetailGameVersion As ComboBox
    Private cmbDetailLoader As ComboBox
    Private chkDetailPrerelease As CheckBox
    Private btnDetailDownload As GlassButton
    Private lblDetailStatus As Label
    Private lstProjectVersions As ListView

    Private ReadOnly categoryItems As New Dictionary(Of String, ListViewItem)(StringComparer.Ordinal)
    Private activeCategory As String = "version"
    Private masterVersionList As New List(Of VersionEntry)()
    Private updatingCategory As Boolean
    Private loaded As Boolean
    Private searching As Boolean
    Private downloading As Boolean
    Private searchRequestId As Integer
    Private detailOpen As Boolean
    Private detailProject As ModrinthProject
    Private detailVersions As New List(Of ModrinthVersion)()
    Private Shared ReadOnly Http As New HttpClient()

    Private Class VersionEntry
        Public Property Source As String
        Public Property Version As String
        Public Property ReleaseTime As String
        Public Property Type As String = "release"
        Public Property Url As String = ""
    End Class

    Public Sub New()
        MyBase.New("版本更新", New Size(880, 500))
        Opacity = 0.93
        BuildUi()
        LoadVersionListsAsync()
    End Sub

    Private Sub BuildUi()
        BuildSidebar()
        BuildVersionHeader()
        BuildVersionList()
        BuildModrinthControls()
        SwitchCategory("version")
    End Sub

    Private Sub BuildSidebar()
        lvCategories = New ListView With {
            .View = View.Details,
            .HeaderStyle = ColumnHeaderStyle.None,
            .FullRowSelect = True,
            .MultiSelect = False,
            .HideSelection = False,
            .ShowGroups = True,
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(18, 38),
            .Size = New Size(150, 260),
            .BorderStyle = BorderStyle.FixedSingle,
            .BackColor = Color.FromArgb(250, 252, 253),
            .ForeColor = Color.FromArgb(44, 58, 70)
        }
        lvCategories.Columns.Add("分类", 132)
        Dim minecraftGroup As New ListViewGroup("Minecraft")
        Dim communityGroup As New ListViewGroup("社区资源")
        lvCategories.Groups.Add(minecraftGroup)
        lvCategories.Groups.Add(communityGroup)
        AddCategoryItem("version", "游戏版本", minecraftGroup)
        AddCategoryItem("mods", "模组", communityGroup)
        AddCategoryItem("modpacks", "整合包", communityGroup)
        AddCategoryItem("datapacks", "数据包", communityGroup)
        AddCategoryItem("resourcepacks", "资源包", communityGroup)
        AddCategoryItem("shaders", "光影包", communityGroup)
        AddHandler lvCategories.SelectedIndexChanged, AddressOf CategorySelected
        Controls.Add(lvCategories)

        Dim note As New Label With {
            .Text = "社区资源来自 Modrinth，仅显示文字信息",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(84, 103, 117),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 308),
            .Size = New Size(150, 48),
            .TextAlign = ContentAlignment.TopLeft
        }
        Controls.Add(note)
    End Sub

    Private Sub AddCategoryItem(key As String, text As String, group As ListViewGroup)
        Dim item As New ListViewItem(text) With {.Tag = key, .Group = group}
        lvCategories.Items.Add(item)
        categoryItems(key) = item
    End Sub

    Private Sub BuildVersionHeader()
        lblPageTitle = New Label With {
            .Text = "Minecraft 版本列表",
            .AutoSize = True,
            .Font = UiDraw.UIFont(11.0F, FontStyle.Bold),
            .ForeColor = Color.FromArgb(39, 57, 73),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 36)
        }
        Controls.Add(lblPageTitle)

        lblSourceStatus = New Label With {
            .Text = "下载源：自动获取中... · 双击版本可安装",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(82, 101, 116),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 66),
            .Size = New Size(560, 20),
            .AutoEllipsis = True
        }
        Controls.Add(lblSourceStatus)

        cmbVersionType = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(8.6F),
            .Location = New Point(620, 34),
            .Size = New Size(130, 25)
        }
        cmbVersionType.Items.AddRange({"正式版", "远古版本", "愚人节版本"})
        cmbVersionType.SelectedIndex = 0
        AddHandler cmbVersionType.SelectedIndexChanged, Sub(sender, e) ApplyVersionFilter()
        Controls.Add(cmbVersionType)

        btnRefresh = New GlassButton With {
            .Text = "刷新",
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(33, 50, 64),
            .Location = New Point(766, 34),
            .Size = New Size(96, 30),
            .FillColor = Color.FromArgb(255, 247, 250, 252),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 213, 226, 235),
            .BorderColor = Color.FromArgb(255, 149, 169, 184),
            .CornerRadius = 4
        }
        AddHandler btnRefresh.Click, AddressOf RefreshListClicked
        Controls.Add(btnRefresh)
    End Sub

    Private Sub BuildVersionList()
        lstVersions = New ListView With {
            .View = View.Details,
            .FullRowSelect = True,
            .MultiSelect = False,
            .HideSelection = False,
            .HeaderStyle = ColumnHeaderStyle.Nonclickable,
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(182, 94),
            .Size = New Size(680, 386),
            .BorderStyle = BorderStyle.FixedSingle,
            .BackColor = Color.FromArgb(250, 252, 253),
            .ForeColor = Color.FromArgb(44, 58, 70)
        }
        lstVersions.Columns.Add("版本", 100)
        lstVersions.Columns.Add("名称", 220)
        lstVersions.Columns.Add("更新时间", 120)
        lstVersions.Columns.Add("简介", 230)
        AddHandler lstVersions.DoubleClick, AddressOf VersionDoubleClicked
        Controls.Add(lstVersions)

        lblLoading = New Label With {
            .Text = "正在自动获取版本列表，请稍候...",
            .AutoSize = False,
            .TextAlign = ContentAlignment.MiddleCenter,
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(58, 80, 98),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 94),
            .Size = New Size(680, 386),
            .Visible = True
        }
        Controls.Add(lblLoading)
    End Sub

    Private Sub BuildModrinthControls()
        txtModrinthSearch = New TextBox With {
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(182, 59),
            .Size = New Size(400, 25),
            .BorderStyle = BorderStyle.FixedSingle
        }
        AddHandler txtModrinthSearch.KeyDown, AddressOf SearchBoxKeyDown
        Controls.Add(txtModrinthSearch)

        btnModrinthSearch = AddButton("搜索", 592, 57, 80)
        AddHandler btnModrinthSearch.Click, AddressOf ModrinthSearchClicked
        btnDownloadSelected = AddButton("查看版本", 680, 57, 110)
        AddHandler btnDownloadSelected.Click, AddressOf OpenSelectedProject
        btnDownloadSelected.Enabled = False

        lblModrinthStatus = New Label With {
            .Text = "来源：Modrinth · 输入关键词搜索，双击条目可下载",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(82, 101, 116),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 90),
            .Size = New Size(680, 18),
            .AutoEllipsis = True
        }
        Controls.Add(lblModrinthStatus)

        lstModrinth = New ListView With {
            .View = View.Details,
            .FullRowSelect = True,
            .MultiSelect = False,
            .HideSelection = False,
            .HeaderStyle = ColumnHeaderStyle.Nonclickable,
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(182, 112),
            .Size = New Size(680, 368),
            .BorderStyle = BorderStyle.FixedSingle,
            .BackColor = Color.FromArgb(250, 252, 253),
            .ForeColor = Color.FromArgb(44, 58, 70)
        }
        lstModrinth.Columns.Add("标题", 220)
        lstModrinth.Columns.Add("介绍", 440)
        AddHandler lstModrinth.SelectedIndexChanged, AddressOf ModrinthSelectionChanged
        AddHandler lstModrinth.DoubleClick, AddressOf OpenSelectedProject
        Controls.Add(lstModrinth)
        BuildProjectDetail()
    End Sub

    Private Sub BuildProjectDetail()
        btnDetailBack = AddButton("返回", 182, 34, 70)
        AddHandler btnDetailBack.Click, Sub(sender, e) CloseProjectDetail()

        lblDetailDescription = New Label With {
            .Text = "",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(76, 93, 108),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 63),
            .Size = New Size(680, 20),
            .AutoEllipsis = True
        }
        Controls.Add(lblDetailDescription)

        lblDetailGameVersion = New Label With {
            .Text = "版本",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(60, 78, 93),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 91)
        }
        Controls.Add(lblDetailGameVersion)
        cmbDetailGameVersion = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(8.5F),
            .Location = New Point(220, 87),
            .Size = New Size(110, 25)
        }
        AddHandler cmbDetailGameVersion.SelectedIndexChanged, Sub(sender, e) FilterProjectVersions()
        Controls.Add(cmbDetailGameVersion)

        lblDetailLoader = New Label With {
            .Text = "加载器",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(60, 78, 93),
            .BackColor = Color.Transparent,
            .Location = New Point(340, 91)
        }
        Controls.Add(lblDetailLoader)
        cmbDetailLoader = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(8.5F),
            .Location = New Point(390, 87),
            .Size = New Size(110, 25)
        }
        AddHandler cmbDetailLoader.SelectedIndexChanged, Sub(sender, e) FilterProjectVersions()
        Controls.Add(cmbDetailLoader)

        chkDetailPrerelease = New CheckBox With {
            .Text = "显示预览版",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(52, 69, 84),
            .BackColor = Color.Transparent,
            .Location = New Point(512, 89),
            .UseMnemonic = False
        }
        AddHandler chkDetailPrerelease.CheckedChanged, Sub(sender, e) FilterProjectVersions()
        Controls.Add(chkDetailPrerelease)

        btnDetailDownload = AddButton("下载选中", 742, 84, 120)
        AddHandler btnDetailDownload.Click, AddressOf DownloadSelectedVersion
        btnDetailDownload.Enabled = False

        lblDetailStatus = New Label With {
            .Text = "",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(82, 101, 116),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 114),
            .Size = New Size(680, 18),
            .AutoEllipsis = True
        }
        Controls.Add(lblDetailStatus)

        lstProjectVersions = New ListView With {
            .View = View.Details,
            .FullRowSelect = True,
            .MultiSelect = False,
            .HideSelection = False,
            .HeaderStyle = ColumnHeaderStyle.Nonclickable,
            .Font = UiDraw.UIFont(8.8F),
            .Location = New Point(182, 136),
            .Size = New Size(680, 344),
            .BorderStyle = BorderStyle.FixedSingle,
            .BackColor = Color.FromArgb(250, 252, 253),
            .ForeColor = Color.FromArgb(44, 58, 70)
        }
        lstProjectVersions.Columns.Add("版本", 170)
        lstProjectVersions.Columns.Add("游戏版本", 150)
        lstProjectVersions.Columns.Add("加载器", 105)
        lstProjectVersions.Columns.Add("发布时间", 95)
        lstProjectVersions.Columns.Add("文件", 160)
        AddHandler lstProjectVersions.SelectedIndexChanged, AddressOf DetailSelectionChanged
        AddHandler lstProjectVersions.DoubleClick, AddressOf DownloadSelectedVersion
        Controls.Add(lstProjectVersions)

        SetDetailVisible(False)
    End Sub

    Private Function AddButton(text As String, x As Integer, y As Integer, width As Integer) As GlassButton
        Dim button As New GlassButton With {
            .Text = text,
            .Font = UiDraw.UIFont(8.5F),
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

    Private Sub SetDetailVisible(visible As Boolean)
        btnDetailBack.Visible = visible
        lblDetailDescription.Visible = visible
        lblDetailGameVersion.Visible = visible
        lblDetailLoader.Visible = visible
        cmbDetailGameVersion.Visible = visible
        cmbDetailLoader.Visible = visible
        chkDetailPrerelease.Visible = visible
        btnDetailDownload.Visible = visible
        lblDetailStatus.Visible = visible
        lstProjectVersions.Visible = visible
    End Sub

    Private Async Sub CategorySelected(sender As Object, e As EventArgs)
        If updatingCategory OrElse lvCategories.SelectedItems.Count = 0 Then Return
        Dim key As String = TryCast(lvCategories.SelectedItems(0).Tag, String)
        If Not String.IsNullOrWhiteSpace(key) Then
            SwitchCategory(key)
            If key <> "version" Then
                txtModrinthSearch.Text = ""
                Await LoadModrinthAsync(key, "")
            End If
        End If
    End Sub

    Private Sub SwitchCategory(key As String)
        activeCategory = key
        detailOpen = False
        detailProject = Nothing
        SetDetailVisible(False)
        lblPageTitle.Location = New Point(182, 36)
        Dim isVersion = String.Equals(key, "version", StringComparison.Ordinal)
        lstVersions.Visible = isVersion AndAlso loaded
        lblLoading.Visible = isVersion AndAlso Not loaded
        lblSourceStatus.Visible = isVersion
        btnRefresh.Visible = isVersion
        cmbVersionType.Visible = isVersion

        txtModrinthSearch.Visible = Not isVersion
        btnModrinthSearch.Visible = Not isVersion
        btnDownloadSelected.Visible = Not isVersion
        lblModrinthStatus.Visible = Not isVersion
        lstModrinth.Visible = Not isVersion

        lblPageTitle.Text = CategoryTitle(key)
        If Not isVersion Then
            lblModrinthStatus.Text = "来源：Modrinth · 正在加载..."
            btnDownloadSelected.Enabled = False
        End If
        UpdateCategorySelection()
    End Sub

    Private Function CategoryTitle(key As String) As String
        Select Case key
            Case "mods" : Return "模组"
            Case "modpacks" : Return "整合包"
            Case "datapacks" : Return "数据包"
            Case "resourcepacks" : Return "资源包"
            Case "shaders" : Return "光影包"
            Case Else : Return "Minecraft 版本列表"
        End Select
    End Function

    Private Function ProjectType(key As String) As String
        Select Case key
            Case "mods" : Return "mod"
            Case "modpacks" : Return "modpack"
            Case "datapacks" : Return "datapack"
            Case "resourcepacks" : Return "resourcepack"
            Case "shaders" : Return "shader"
            Case Else : Return ""
        End Select
    End Function

    Private Sub UpdateCategorySelection()
        updatingCategory = True
        Try
            For Each pair In categoryItems
                Dim selected = String.Equals(pair.Key, activeCategory, StringComparison.Ordinal)
                pair.Value.Selected = selected
                If selected Then
                    pair.Value.Focused = True
                    lvCategories.EnsureVisible(pair.Value.Index)
                End If
            Next
        Finally
            updatingCategory = False
        End Try
    End Sub

    Private Async Sub SearchBoxKeyDown(sender As Object, e As KeyEventArgs)
        If e.KeyCode = Keys.Enter Then
            e.SuppressKeyPress = True
            If activeCategory <> "version" Then Await LoadModrinthAsync(activeCategory, txtModrinthSearch.Text.Trim())
        End If
    End Sub

    Private Async Sub ModrinthSearchClicked(sender As Object, e As EventArgs)
        If activeCategory = "version" OrElse searching Then Return
        Await LoadModrinthAsync(activeCategory, txtModrinthSearch.Text.Trim())
    End Sub

    Private Async Function LoadModrinthAsync(category As String, query As String) As Task
        If category = "version" Then Return
        searching = True
        searchRequestId += 1
        Dim requestId = searchRequestId
        btnModrinthSearch.Enabled = False
        btnDownloadSelected.Enabled = False
        lstModrinth.Items.Clear()
        lblModrinthStatus.Text = "来源：Modrinth · 正在搜索..."
        Try
            Dim projects = Await ModrinthService.SearchAsync(ProjectType(category), query)
            If requestId <> searchRequestId OrElse category <> activeCategory Then Return
            For Each project In projects
                Dim row As New ListViewItem(project.Title)
                row.SubItems.Add(project.Description)
                row.Tag = project
                lstModrinth.Items.Add(row)
            Next
            lblModrinthStatus.Text = "来源：Modrinth · 显示 " & projects.Count & " 个结果；双击或点击「查看版本」"
        Catch ex As Exception
            If requestId = searchRequestId Then
                lblModrinthStatus.Text = "Modrinth 搜索失败：" & ex.Message
            End If
        Finally
            If requestId = searchRequestId Then
                searching = False
                btnModrinthSearch.Enabled = True
            End If
        End Try
    End Function

    Private Sub ModrinthSelectionChanged(sender As Object, e As EventArgs)
        If lstModrinth IsNot Nothing Then
            btnDownloadSelected.Enabled = Not downloading AndAlso lstModrinth.SelectedItems.Count > 0
        End If
    End Sub

    Private Async Sub OpenSelectedProject(sender As Object, e As EventArgs)
        If detailOpen OrElse activeCategory = "version" OrElse lstModrinth.SelectedItems.Count = 0 Then Return
        Dim project = TryCast(lstModrinth.SelectedItems(0).Tag, ModrinthProject)
        If project Is Nothing Then Return
        Await OpenProjectDetailAsync(project)
    End Sub

    Private Async Function OpenProjectDetailAsync(project As ModrinthProject) As Task
        detailOpen = True
        detailProject = project
        txtModrinthSearch.Visible = False
        btnModrinthSearch.Visible = False
        btnDownloadSelected.Visible = False
        lblModrinthStatus.Visible = False
        lstModrinth.Visible = False
        SetDetailVisible(True)

        lblPageTitle.Text = project.Title
        lblPageTitle.Location = New Point(260, 36)
        Dim author As String = If(String.IsNullOrWhiteSpace(project.Author), "未知", project.Author)
        lblDetailDescription.Text = "作者：" & author & " · " & project.Description
        lblDetailStatus.Text = "正在加载版本列表..."
        btnDetailDownload.Enabled = False
        lstProjectVersions.Items.Clear()
        cmbDetailGameVersion.Items.Clear()
        cmbDetailLoader.Items.Clear()
        Try
            Dim versions = Await ModrinthService.GetVersionsAsync(project)
            If Not detailOpen OrElse Not Object.ReferenceEquals(detailProject, project) Then Return
            detailVersions = versions
            PopulateDetailFilters()
            FilterProjectVersions()
        Catch ex As Exception
            If detailOpen Then lblDetailStatus.Text = "加载版本失败：" & ex.Message
        End Try
    End Function

    Private Sub CloseProjectDetail()
        detailOpen = False
        detailProject = Nothing
        SetDetailVisible(False)
        lblPageTitle.Text = CategoryTitle(activeCategory)
        lblPageTitle.Location = New Point(182, 36)
        txtModrinthSearch.Visible = True
        btnModrinthSearch.Visible = True
        btnDownloadSelected.Visible = True
        lblModrinthStatus.Visible = True
        lstModrinth.Visible = True
        btnDownloadSelected.Enabled = lstModrinth.SelectedItems.Count > 0
    End Sub

    Private Sub PopulateDetailFilters()
        cmbDetailGameVersion.Items.Clear()
        cmbDetailGameVersion.Items.Add("全部")
        Dim gameVersions = detailVersions.SelectMany(Function(item) item.GameVersions).
            Distinct(StringComparer.OrdinalIgnoreCase).
            OrderByDescending(Function(item) item, StringComparer.OrdinalIgnoreCase)
        For Each item In gameVersions
            cmbDetailGameVersion.Items.Add(item)
        Next
        cmbDetailGameVersion.SelectedIndex = 0

        cmbDetailLoader.Items.Clear()
        cmbDetailLoader.Items.Add("全部")
        Dim loaders = detailVersions.SelectMany(Function(item) item.Loaders).
            Select(AddressOf LoaderLabel).
            Distinct(StringComparer.OrdinalIgnoreCase).
            OrderBy(Function(item) item, StringComparer.OrdinalIgnoreCase)
        For Each item In loaders
            cmbDetailLoader.Items.Add(item)
        Next
        cmbDetailLoader.SelectedIndex = 0
        chkDetailPrerelease.Checked = False
    End Sub

    Private Sub FilterProjectVersions()
        If lstProjectVersions Is Nothing OrElse detailVersions Is Nothing Then Return
        Dim selectedGame As String = If(cmbDetailGameVersion.SelectedItem IsNot Nothing,
                                        cmbDetailGameVersion.SelectedItem.ToString(), "全部")
        Dim selectedLoader As String = If(cmbDetailLoader.SelectedItem IsNot Nothing,
                                          cmbDetailLoader.SelectedItem.ToString(), "全部")
        Dim showPrerelease As Boolean = chkDetailPrerelease.Checked

        lstProjectVersions.BeginUpdate()
        Try
            lstProjectVersions.Items.Clear()
            Dim shown As Integer = 0
            For Each version In detailVersions
                If Not showPrerelease AndAlso Not String.Equals(version.VersionType, "release", StringComparison.OrdinalIgnoreCase) Then
                    Continue For
                End If
                If selectedGame <> "全部" AndAlso
                   Not version.GameVersions.Any(Function(item) String.Equals(item, selectedGame, StringComparison.OrdinalIgnoreCase)) Then
                    Continue For
                End If
                If selectedLoader <> "全部" AndAlso
                   Not version.Loaders.Any(Function(item) String.Equals(LoaderLabel(item), selectedLoader, StringComparison.OrdinalIgnoreCase)) Then
                    Continue For
                End If

                Dim row As New ListViewItem(If(String.IsNullOrWhiteSpace(version.VersionNumber), version.Name, version.VersionNumber))
                row.SubItems.Add(String.Join(", ", version.GameVersions))
                row.SubItems.Add(String.Join(", ", version.Loaders.Select(AddressOf LoaderLabel)))
                row.SubItems.Add(If(version.DatePublished = DateTime.MinValue, "", version.DatePublished.ToString("yyyy-MM-dd")))
                row.SubItems.Add(If(version.PrimaryFile Is Nothing, "", version.PrimaryFile.FileName))
                row.Tag = version
                lstProjectVersions.Items.Add(row)
                shown += 1
            Next
            lblDetailStatus.Text = "筛选结果 " & shown & " 个版本 · 双击版本或点击「下载选中」"
        Finally
            lstProjectVersions.EndUpdate()
        End Try
        btnDetailDownload.Enabled = False
    End Sub

    Private Function LoaderLabel(value As String) As String
        Select Case If(value, "").ToLowerInvariant()
            Case "fabric" : Return "Fabric"
            Case "forge" : Return "Forge"
            Case "neoforge" : Return "NeoForge"
            Case "quilt" : Return "Quilt"
            Case "liteloader" : Return "LiteLoader"
            Case Else : Return value
        End Select
    End Function

    Private Sub DetailSelectionChanged(sender As Object, e As EventArgs)
        If btnDetailDownload IsNot Nothing Then
            btnDetailDownload.Enabled = detailOpen AndAlso Not downloading AndAlso
                                        lstProjectVersions.SelectedItems.Count > 0
        End If
    End Sub

    Private Async Sub DownloadSelectedVersion(sender As Object, e As EventArgs)
        If downloading OrElse Not detailOpen OrElse lstProjectVersions.SelectedItems.Count = 0 Then Return
        Dim version = TryCast(lstProjectVersions.SelectedItems(0).Tag, ModrinthVersion)
        If version Is Nothing OrElse version.PrimaryFile Is Nothing Then
            lblDetailStatus.Text = "该版本没有可下载的主文件。"
            Return
        End If

        Dim chosenFolder As String = ChooseDownloadFolder(activeCategory)
        If String.IsNullOrWhiteSpace(chosenFolder) Then Return

        downloading = True
        btnDetailDownload.Enabled = False
        btnDetailBack.Enabled = False
        Cursor = Cursors.WaitCursor
        Try
            Dim resourceFile = version.PrimaryFile
            Dim destination As String = Path.Combine(chosenFolder, Path.GetFileName(resourceFile.FileName))
            If File.Exists(destination) Then
                If MessageBox.Show(Me, "文件已存在，是否覆盖？" & vbCrLf & destination, "下载资源",
                                   MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            End If
            Dim progress As New Progress(Of Integer)(Sub(value)
                                                         If Not IsDisposed Then
                                                             lblDetailStatus.Text = "正在下载 " & resourceFile.FileName & "... " & value & "%"
                                                         End If
                                                     End Sub)
            Dim savedPath = Await ModrinthService.DownloadFileAsync(resourceFile.Url, chosenFolder, resourceFile.FileName,
                                                                     progress, Threading.CancellationToken.None)
            lblDetailStatus.Text = "下载完成：" & savedPath
        Catch ex As Exception
            lblDetailStatus.Text = "下载失败：" & ex.Message
        Finally
            Cursor = Cursors.Default
            downloading = False
            btnDetailBack.Enabled = True
            btnDetailDownload.Enabled = lstProjectVersions.SelectedItems.Count > 0
        End Try
    End Sub

    Private Function ChooseDownloadFolder(category As String) As String
        Dim defaultFolder = DefaultDownloadFolder(category)
        Using dialog As New FolderBrowserDialog()
            dialog.Description = "选择保存目录（模组默认保存到游戏目录下的 mods）"
            dialog.UseDescriptionForTitle = True
            Dim root = LauncherApi.MinecraftDirectory
            If Directory.Exists(defaultFolder) Then
                dialog.SelectedPath = defaultFolder
            ElseIf Directory.Exists(root) Then
                dialog.SelectedPath = root
            Else
                dialog.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            End If
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return ""
            Return dialog.SelectedPath
        End Using
    End Function

    Private Function DefaultDownloadFolder(category As String) As String
        Dim root = LauncherApi.MinecraftDirectory
        Select Case category
            Case "mods" : Return Path.Combine(root, "mods")
            Case "resourcepacks" : Return Path.Combine(root, "resourcepacks")
            Case "shaders" : Return Path.Combine(root, "shaderpacks")
            Case "modpacks" : Return Path.Combine(root, "modpacks")
            Case "datapacks" : Return Path.Combine(root, "saves")
            Case Else : Return root
        End Select
    End Function

    Private Sub RefreshListClicked(sender As Object, e As EventArgs)
        If activeCategory <> "version" Then Return
        btnRefresh.Enabled = False
        loaded = False
        lstVersions.Visible = False
        lblLoading.Visible = True
        lblLoading.Text = "正在刷新版本列表，请稍候..."
        lblSourceStatus.Text = "下载源：自动检测中..."
        LoadVersionListsAsync()
    End Sub

    Private Sub VersionDoubleClicked(sender As Object, e As EventArgs)
        If activeCategory <> "version" OrElse lstVersions.SelectedItems.Count = 0 Then Return
        Dim entry = TryCast(lstVersions.SelectedItems(0).Tag, VersionEntry)
        If entry Is Nothing Then Return
        Using dialog As New VersionInstallForm(entry.Version, entry.Url)
            dialog.ShowDialog(Me)
        End Using
    End Sub

    Private Async Sub LoadVersionListsAsync()
        Try
            Dim mojangTask = FetchManifestVersionsAsync(MojangManifestUrl, "Mojang")
            Dim bmclTask = FetchManifestVersionsAsync(BmclManifestUrl, "BMCLAPI")
            Await Task.WhenAll(mojangTask, bmclTask)

            Dim mojangList = mojangTask.Result
            Dim bmclList = bmclTask.Result
            Dim merged As New Dictionary(Of String, VersionEntry)(StringComparer.Ordinal)
            For Each item In mojangList
                merged(item.Version) = item
            Next
            For Each item In bmclList
                If Not merged.ContainsKey(item.Version) Then merged(item.Version) = item
            Next

            If merged.Count = 0 Then
                ShowFallbackData()
                lblSourceStatus.Text = "下载源：在线获取失败，已使用内置列表"
            Else
                Dim sources As New List(Of String)()
                If mojangList.Count > 0 Then sources.Add("Mojang")
                If bmclList.Count > 0 Then sources.Add("BMCLAPI")
                lblSourceStatus.Text = "下载源：自动（" & String.Join(" + ", sources) & "） · 双击版本安装"
                masterVersionList = merged.Values.
                    OrderByDescending(Function(item) item.ReleaseTime).
                    ToList()
                ApplyVersionFilter()
            End If
            loaded = True
        Catch ex As Exception
            ShowFallbackData()
            lblSourceStatus.Text = "下载源：自动获取失败，已使用内置列表"
            loaded = True
        Finally
            btnRefresh.Enabled = True
            If activeCategory = "version" Then
                lstVersions.Visible = True
                lblLoading.Visible = False
            End If
        End Try
    End Sub

    Private Shared Function GetManifestString(element As JsonElement, propertyName As String) As String
        Dim value As JsonElement
        If element.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.String Then
            Return value.GetString()
        End If
        Return ""
    End Function

    Private Async Function FetchManifestVersionsAsync(manifestUrl As String, sourceName As String) As Task(Of List(Of VersionEntry))
        Dim result As New List(Of VersionEntry)
        Try
            Using cts As New Threading.CancellationTokenSource(TimeSpan.FromSeconds(10))
                Dim json = Await Http.GetStringAsync(manifestUrl, cts.Token)
                Using doc = JsonDocument.Parse(json)
                    Dim versions = doc.RootElement.GetProperty("versions")
                    For Each version In versions.EnumerateArray()
                        result.Add(New VersionEntry With {
                            .Source = sourceName,
                            .Version = version.GetProperty("id").GetString(),
                            .ReleaseTime = version.GetProperty("releaseTime").GetString(),
                            .Type = version.GetProperty("type").GetString(),
                            .Url = GetManifestString(version, "url")
                        })
                    Next
                End Using
            End Using
        Catch
        End Try
        Return result
    End Function

    Private Shared ReadOnly AprilFoolsVersions As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "2.0", "15w14a", "1.RV-Pre1", "3D Shareware v1.34",
        "20w14infinite", "22w13oneBlockAtATime", "23w13a_or_b",
        "24w14potato", "25w14craftmine"
    }

    Private Sub ApplyVersionFilter()
        If cmbVersionType Is Nothing OrElse lstVersions Is Nothing OrElse masterVersionList Is Nothing Then Return
        Dim category As String = If(cmbVersionType.SelectedItem IsNot Nothing,
                                    cmbVersionType.SelectedItem.ToString(), "正式版")
        Dim filtered = masterVersionList.Where(Function(item)
                                                   Select Case category
                                                       Case "远古版本"
                                                           Return String.Equals(item.Type, "old_alpha", StringComparison.OrdinalIgnoreCase) OrElse
                                                                  String.Equals(item.Type, "old_beta", StringComparison.OrdinalIgnoreCase)
                                                       Case "愚人节版本"
                                                           Return AprilFoolsVersions.Contains(item.Version)
                                                       Case Else
                                                           Return Not AprilFoolsVersions.Contains(item.Version) AndAlso
                                                                  String.Equals(item.Type, "release", StringComparison.OrdinalIgnoreCase)
                                                   End Select
                                               End Function).
            OrderByDescending(Function(item) item.ReleaseTime).
            ToList()
        PopulateVersions(filtered)
    End Sub

    Private Sub PopulateVersions(entries As List(Of VersionEntry))
        lstVersions.BeginUpdate()
        Try
            lstVersions.Items.Clear()
            For Each entry In entries
                Dim displayTime As String = entry.ReleaseTime
                Dim parsedDate As DateTime
                If DateTime.TryParse(entry.ReleaseTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, parsedDate) Then
                    displayTime = parsedDate.ToString("yyyy-MM-dd")
                End If
                Dim row As New ListViewItem(entry.Version)
                row.SubItems.Add("Minecraft " & entry.Version)
                row.SubItems.Add(displayTime)
                row.SubItems.Add(VersionTypeLabel(entry))
                row.Tag = entry
                lstVersions.Items.Add(row)
            Next
        Finally
            lstVersions.EndUpdate()
        End Try
        lblLoading.Visible = False
        lstVersions.Visible = activeCategory = "version"
    End Sub

    Private Function VersionTypeLabel(entry As VersionEntry) As String
        If AprilFoolsVersions.Contains(entry.Version) Then Return "愚人节版"
        If String.Equals(entry.Type, "old_alpha", StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(entry.Type, "old_beta", StringComparison.OrdinalIgnoreCase) Then Return "远古版"
        Return "正式版"
    End Function

    Private Sub ShowFallbackData()
        Dim fallback As New List(Of VersionEntry)
        Dim baseVersions = {
            ("1.20.1", "2023-06-12T12:00:00+00:00"),
            ("1.19.4", "2023-03-14T12:00:00+00:00"),
            ("1.18.2", "2022-02-28T12:00:00+00:00"),
            ("1.16.5", "2021-01-14T12:00:00+00:00"),
            ("1.12.2", "2017-09-18T12:00:00+00:00"),
            ("1.8.9", "2015-12-09T12:00:00+00:00"),
            ("1.7.10", "2014-05-14T12:00:00+00:00"),
            ("1.6.4", "2013-09-19T12:00:00+00:00")
        }
        For Each version In baseVersions
            fallback.Add(New VersionEntry With {
                .Source = "Mojang",
                .Version = version.Item1,
                .ReleaseTime = version.Item2,
                .Type = "release"
            })
        Next
        masterVersionList = fallback
        ApplyVersionFilter()
    End Sub
End Class