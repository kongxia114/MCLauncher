Imports System.Collections.Generic
Imports System.Drawing
Imports System.Globalization
Imports System.Linq
Imports System.Net.Http
Imports System.Text.Json
Imports System.Threading.Tasks
Imports System.Windows.Forms

Public Class UpdateForm
    Inherits LauncherDialog

    Private Const MojangManifestUrl As String = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"
    Private Const BmclManifestUrl As String = "https://bmclapi2.bangbang93.com/mc/game/version_manifest.json"
    Private Const MaxVersionsToShow As Integer = 80

    Private rbSimple As RadioButton
    Private rbVanilla As RadioButton
    Private rbForge As RadioButton
    Private rbForgeOptiFine As RadioButton
    Private cmbVersion As ComboBox
    Private lstVersions As ListView
    Private lvCategories As ListView
    Private lblLoading As Label
    Private lblPlaceholder As Label
    Private lblPageTitle As Label
    Private lblSourceStatus As Label
    Private btnRefresh As GlassButton
    Private panelVersionActions As GlassPanel

    Private ReadOnly categoryItems As New Dictionary(Of String, ListViewItem)(StringComparer.Ordinal)
    Private activeCategory As String = "version"
    Private updatingCategory As Boolean
    Private masterVersionList As New List(Of VersionEntry)
    Private loaded As Boolean
    Private Shared ReadOnly Http As New HttpClient()

    Private Class VersionEntry
        Public Property Source As String
        Public Property Version As String
        Public Property ReleaseTime As String
    End Class

    Public Sub New()
        MyBase.New("版本更新", New Size(880, 500))
        Opacity = 0.93
        BuildUi()
        LoadVersionListsAsync()
    End Sub

    Private Sub BuildUi()
        BuildSidebar()
        BuildHeader()
        BuildVersionList()
        BuildVersionActions()
        BuildFooter()
        SwitchCategory("version", False)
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
            .Text = "更多下载内容后续接入",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(84, 103, 117),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 308),
            .Size = New Size(150, 32),
            .TextAlign = ContentAlignment.TopLeft
        }
        Controls.Add(note)
    End Sub

    Private Sub AddCategoryItem(key As String, text As String, group As ListViewGroup)
        Dim item As New ListViewItem(text) With {.Tag = key, .Group = group}
        lvCategories.Items.Add(item)
        categoryItems(key) = item
    End Sub

    Private Sub BuildHeader()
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
            .Text = "下载源：自动获取中...",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.2F),
            .ForeColor = Color.FromArgb(82, 101, 116),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 66),
            .Size = New Size(560, 20),
            .AutoEllipsis = True
        }
        Controls.Add(lblSourceStatus)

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
            .Size = New Size(680, 290),
            .BorderStyle = BorderStyle.FixedSingle,
            .BackColor = Color.FromArgb(250, 252, 253),
            .ForeColor = Color.FromArgb(44, 58, 70)
        }
        lstVersions.Columns.Add("版本", 90)
        lstVersions.Columns.Add("名称", 210)
        lstVersions.Columns.Add("更新时间", 110)
        lstVersions.Columns.Add("简介", 250)
        AddHandler lstVersions.SelectedIndexChanged, AddressOf VersionSelected
        Controls.Add(lstVersions)

        lblLoading = New Label With {
            .Text = "正在自动获取版本列表，请稍候...",
            .AutoSize = False,
            .TextAlign = ContentAlignment.MiddleCenter,
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(58, 80, 98),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 94),
            .Size = New Size(680, 290),
            .Visible = True
        }
        Controls.Add(lblLoading)

        lblPlaceholder = New Label With {
            .Text = "该分类将在后续版本接入",
            .AutoSize = False,
            .TextAlign = ContentAlignment.MiddleCenter,
            .Font = UiDraw.UIFont(10.0F),
            .ForeColor = Color.FromArgb(72, 92, 108),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 94),
            .Size = New Size(680, 290),
            .Visible = False
        }
        Controls.Add(lblPlaceholder)
    End Sub

    Private Sub BuildVersionActions()
        panelVersionActions = New GlassPanel With {
            .Location = New Point(182, 398),
            .Size = New Size(680, 78),
            .FillColor = Color.FromArgb(214, 255, 255, 255),
            .BorderColor = Color.FromArgb(120, 255, 255, 255),
            .CornerRadius = 5
        }
        Controls.Add(panelVersionActions)

        rbSimple = AddRadio(panelVersionActions, "简单整合", 8, 22, True)
        rbVanilla = AddRadio(panelVersionActions, "官方原版", 92, 22, False)
        rbForge = AddRadio(panelVersionActions, "Forge", 175, 22, False)
        rbForgeOptiFine = AddRadio(panelVersionActions, "Forge+OptiFine", 248, 22, False)

        cmbVersion = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(350, 17),
            .Size = New Size(90, 25)
        }
        panelVersionActions.Controls.Add(cmbVersion)

        Dim btnSounds As GlassButton = AddButton(panelVersionActions, "补全文件", 450, 15, 90)
        Dim btnUpdate As GlassButton = AddButton(panelVersionActions, "下载游戏", 548, 15, 90, True)
        AddHandler btnSounds.Click, Sub(sender, e) LauncherApi.Backend.UpdateSounds()
        AddHandler btnUpdate.Click, AddressOf UpdateGame
    End Sub

    Private Sub BuildFooter()
        Dim footer As New Label With {
            .Text = "版本列表会自动在 Mojang 与 BMCLAPI 之间选择可用源；模组版本安装方式后续接入。",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(84, 101, 115),
            .BackColor = Color.Transparent,
            .Location = New Point(182, 482),
            .Size = New Size(680, 16),
            .AutoEllipsis = True
        }
        Controls.Add(footer)
    End Sub

    Private Sub CategorySelected(sender As Object, e As EventArgs)
        If updatingCategory OrElse lvCategories.SelectedItems.Count = 0 Then Return
        Dim key As String = TryCast(lvCategories.SelectedItems(0).Tag, String)
        If Not String.IsNullOrWhiteSpace(key) Then SwitchCategory(key, True)
    End Sub

    Private Sub SwitchCategory(key As String, userInitiated As Boolean)
        activeCategory = key
        Dim isVersion = String.Equals(key, "version", StringComparison.Ordinal)
        lstVersions.Visible = isVersion AndAlso loaded
        lblLoading.Visible = isVersion AndAlso Not loaded
        lblPlaceholder.Visible = Not isVersion
        panelVersionActions.Visible = isVersion
        lblSourceStatus.Visible = isVersion
        btnRefresh.Visible = isVersion
        lblPageTitle.Text = CategoryTitle(key)
        If Not isVersion Then
            lblPlaceholder.Text = "「" & CategoryTitle(key) & "」下载将在后续版本接入"
            lblSourceStatus.Text = "下载源：自动获取"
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
                lblSourceStatus.Text = "下载源：自动（" & String.Join(" + ", sources) & "）"
                masterVersionList = merged.Values.
                    OrderByDescending(Function(item) item.ReleaseTime).
                    Take(MaxVersionsToShow).
                    ToList()
                PopulateVersions(masterVersionList)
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

    Private Async Function FetchManifestVersionsAsync(manifestUrl As String, sourceName As String) As Task(Of List(Of VersionEntry))
        Dim result As New List(Of VersionEntry)
        Try
            Using cts As New Threading.CancellationTokenSource(TimeSpan.FromSeconds(10))
                Dim json = Await Http.GetStringAsync(manifestUrl, cts.Token)
                Using doc = JsonDocument.Parse(json)
                    Dim versions = doc.RootElement.GetProperty("versions")
                    For Each version In versions.EnumerateArray()
                        If version.GetProperty("type").GetString() <> "release" Then Continue For
                        result.Add(New VersionEntry With {
                            .Source = sourceName,
                            .Version = version.GetProperty("id").GetString(),
                            .ReleaseTime = version.GetProperty("releaseTime").GetString()
                        })
                    Next
                End Using
            End Using
        Catch
        End Try
        Return result
    End Function

    Private Sub PopulateVersions(entries As List(Of VersionEntry))
        lstVersions.BeginUpdate()
        Try
            lstVersions.Items.Clear()
            cmbVersion.Items.Clear()
            For Each entry In entries
                Dim displayTime As String = entry.ReleaseTime
                Dim parsedDate As DateTime
                If DateTime.TryParse(entry.ReleaseTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, parsedDate) Then
                    displayTime = parsedDate.ToString("yyyy-MM-dd")
                End If
                Dim row As New ListViewItem(entry.Version)
                row.SubItems.Add("Minecraft " & entry.Version)
                row.SubItems.Add(displayTime)
                row.SubItems.Add("正式版")
                row.Tag = entry
                lstVersions.Items.Add(row)
                If Not cmbVersion.Items.Contains(entry.Version) Then cmbVersion.Items.Add(entry.Version)
            Next
        Finally
            lstVersions.EndUpdate()
        End Try

        lblLoading.Visible = False
        lstVersions.Visible = activeCategory = "version"
        If lstVersions.Items.Count > 0 Then
            lstVersions.Items(0).Selected = True
            lstVersions.Items(0).Focused = True
            cmbVersion.SelectedIndex = 0
        End If
    End Sub

    Private Sub VersionSelected(sender As Object, e As EventArgs)
        If lstVersions.SelectedItems.Count = 0 Then Return
        Dim version = lstVersions.SelectedItems(0).SubItems(0).Text
        If cmbVersion.Items.Contains(version) Then cmbVersion.SelectedItem = version
    End Sub

    Private Function AddRadio(parent As Control, text As String, x As Integer, y As Integer, selected As Boolean) As RadioButton
        Dim radio As New RadioButton With {
            .Text = text,
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(38, 55, 70),
            .BackColor = Color.Transparent,
            .Location = New Point(x, y),
            .Checked = selected
        }
        parent.Controls.Add(radio)
        Return radio
    End Function

    Private Function AddButton(parent As Control, text As String, x As Integer, y As Integer, width As Integer,
                               Optional accent As Boolean = False) As GlassButton
        Dim button As New GlassButton With {
            .Text = text,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(33, 50, 64),
            .Location = New Point(x, y),
            .Size = New Size(width, 34),
            .FillColor = If(accent, Color.FromArgb(255, 247, 250, 252), Color.FromArgb(255, 228, 236, 243)),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 213, 226, 235),
            .BorderColor = Color.FromArgb(255, 149, 169, 184),
            .CornerRadius = 4
        }
        parent.Controls.Add(button)
        Return button
    End Function

    Private Sub UpdateGame(sender As Object, e As EventArgs)
        Dim kind As String
        If rbForgeOptiFine.Checked Then
            kind = "Forge+OptiFine"
        ElseIf rbForge.Checked Then
            kind = "Forge"
        ElseIf rbVanilla.Checked Then
            kind = "官方原版"
        Else
            kind = "简单整合"
        End If

        If lstVersions.SelectedItems.Count = 0 OrElse cmbVersion.SelectedItem Is Nothing Then Return
        Dim entry = TryCast(lstVersions.SelectedItems(0).Tag, VersionEntry)
        If entry Is Nothing Then Return
        Dim source As String = If(entry.Source.Contains("BMCLAPI"), "BMCLAPI", "Mojang")
        Dim version As String = cmbVersion.SelectedItem.ToString()
        LauncherApi.Backend.UpdateGame(kind, source & "|" & version)
    End Sub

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
            fallback.Add(New VersionEntry With {.Source = "Mojang", .Version = version.Item1, .ReleaseTime = version.Item2})
        Next
        masterVersionList = fallback
        PopulateVersions(fallback)
    End Sub
End Class