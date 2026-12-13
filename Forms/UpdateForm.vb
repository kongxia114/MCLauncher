Imports System.Drawing
Imports System.Windows.Forms
Imports System.Net.Http
Imports System.Text.Json
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Collections.Generic
Imports System.Globalization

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
    Private lblLoading As Label

    Private cmbSourceFilter As ComboBox
    Private btnRefresh As GlassButton

    Private masterVersionList As New List(Of VersionEntry)
    Private Shared ReadOnly Http As New HttpClient()

    Public Sub New()
        ' 窗口高度加到 460
        MyBase.New("版本更新", New Size(820, 460))
        Opacity = 0.93
        BuildUi()
    End Sub

    Private Sub BuildUi()
        ' ================= 顶部区域 =================
        ' 整体下移 15px 以避开标题栏的干扰

        ' 第一行：左侧标题
        Dim listTitle As New Label With {
            .Text = "原版版本列表",
            .AutoSize = True,
            .Font = UiDraw.UIFont(10.0F, FontStyle.Bold),
            .ForeColor = Color.FromArgb(42, 59, 74),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 32) ' Y = 32
        }
        Controls.Add(listTitle)

        ' 第一行：右侧过滤组件（左对齐排布，不再靠右）
        Dim lblSource As New Label With {
            .Text = "下载源:",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(99, 114, 127),
            .BackColor = Color.Transparent,
            .Location = New Point(480, 35) ' 位于标题右侧
        }
        Controls.Add(lblSource)

        cmbSourceFilter = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(535, 31),
            .Size = New Size(120, 25)
        }
        cmbSourceFilter.Items.AddRange({"全部显示", "Mojang 官方", "BMCLAPI 镜像"})
        cmbSourceFilter.SelectedIndex = 0
        AddHandler cmbSourceFilter.SelectedIndexChanged, AddressOf FilterVersions
        Controls.Add(cmbSourceFilter)

        btnRefresh = New GlassButton With {
            .Text = "刷新",
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(33, 50, 64),
            .Location = New Point(670, 29),
            .Size = New Size(73, 28),
            .FillColor = Color.FromArgb(255, 247, 250, 252),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 213, 226, 235),
            .BorderColor = Color.FromArgb(255, 149, 169, 184),
            .CornerRadius = 4
        }
        AddHandler btnRefresh.Click, AddressOf RefreshListClicked
        Controls.Add(btnRefresh)

        ' 第二行：左侧提示
        Dim listHint As New Label With {
            .Text = "按发布时间降序排列，最多加载 " & MaxVersionsToShow & " 个版本。",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(99, 114, 127),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 58) ' Y = 58
        }
        Controls.Add(listHint)

        ' ================= 列表区域 =================
        lstVersions = New ListView With {
            .View = View.Details,
            .FullRowSelect = True,
            .MultiSelect = False,
            .HideSelection = False,
            .HeaderStyle = ColumnHeaderStyle.Nonclickable,
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(18, 85), ' Y = 85
            .Size = New Size(766, 250),    ' 高度 250
            .BorderStyle = BorderStyle.FixedSingle,
            .BackColor = Color.FromArgb(250, 252, 253),
            .ForeColor = Color.FromArgb(44, 58, 70)
        }
        ' 【修复】“源”列加宽到 90，确保 BMCLAPI 不被截断
        lstVersions.Columns.Add("源", 90)
        lstVersions.Columns.Add("版本", 90)
        lstVersions.Columns.Add("名称", 160)
        lstVersions.Columns.Add("更新时间", 120)
        lstVersions.Columns.Add("简介", 300)
        Controls.Add(lstVersions)
        AddHandler lstVersions.SelectedIndexChanged, AddressOf VersionSelected

        lblLoading = New Label With {
            .Text = "正在获取版本列表，请稍候…",
            .AutoSize = False,
            .TextAlign = ContentAlignment.MiddleCenter,
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(60, 82, 100),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 85),
            .Size = New Size(766, 250),
            .Visible = True
        }
        Controls.Add(lblLoading)
        lblLoading.BringToFront()

        ' ================= 底部操作面板 =================
        Dim panel As New GlassPanel With {
            .Location = New Point(18, 348), ' Y = 348
            .Size = New Size(766, 62),
            .FillColor = Color.FromArgb(214, 255, 255, 255),
            .BorderColor = Color.FromArgb(120, 255, 255, 255),
            .CornerRadius = 5
        }
        Controls.Add(panel)

        rbSimple = AddRadio(panel, "简单整合", 14, 20, True)
        rbVanilla = AddRadio(panel, "官方原版", 112, 20, False)
        rbForge = AddRadio(panel, "Forge", 210, 20, False)
        rbForgeOptiFine = AddRadio(panel, "Forge+OptiFine", 286, 20, False)

        cmbVersion = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(9.0F),
            .Location = New Point(420, 15),
            .Size = New Size(100, 25)
        }
        panel.Controls.Add(cmbVersion)

        Dim btnSounds As GlassButton = AddButton(panel, "补全文件", 535, 13, 116)
        Dim btnUpdate As GlassButton = AddButton(panel, "下载游戏", 658, 13, 94, True)
        AddHandler btnSounds.Click, Sub(sender, e) LauncherApi.Backend.UpdateSounds()
        AddHandler btnUpdate.Click, AddressOf UpdateGame

        Dim status As New Label With {
            .Text = "更新接口已预留，后续接入下载、校验与进度显示。",
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(104, 119, 132),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 425) ' Y = 425
        }
        Controls.Add(status)

        ShowFallbackData()
        LoadVersionListsAsync()
    End Sub

    Private Sub RefreshListClicked(sender As Object, e As EventArgs)
        btnRefresh.Enabled = False
        lblLoading.Text = "正在刷新版本列表…"
        lblLoading.Visible = True
        LoadVersionListsAsync()
    End Sub

    Private Async Sub LoadVersionListsAsync()
        Try
            Dim mojangTask = FetchManifestVersionsAsync(MojangManifestUrl, "Mojang")
            Dim bmclTask = FetchManifestVersionsAsync(BmclManifestUrl, "BMCLAPI")
            Await Task.WhenAll(mojangTask, bmclTask)

            Dim mojangList = mojangTask.Result
            Dim bmclList = bmclTask.Result

            Dim combinedDict As New Dictionary(Of String, VersionEntry)

            For Each v In mojangList
                combinedDict(v.Version) = v
            Next
            For Each v In bmclList
                If Not combinedDict.ContainsKey(v.Version) Then
                    combinedDict(v.Version) = v
                End If
            Next

            Dim sortedVersions = combinedDict.Values.
                OrderByDescending(Function(v) v.ReleaseTime).
                Take(MaxVersionsToShow).
                ToList()

            masterVersionList.Clear()
            For Each v In sortedVersions
                masterVersionList.Add(New VersionEntry With {.Source = "Mojang", .Version = v.Version, .ReleaseTime = v.ReleaseTime})
                masterVersionList.Add(New VersionEntry With {.Source = "BMCLAPI", .Version = v.Version, .ReleaseTime = v.ReleaseTime})
            Next

            FilterVersions(Nothing, EventArgs.Empty)

        Catch ex As Exception
            lblLoading.Text = "获取列表失败，请检查网络后点击刷新重试。"
        Finally
            btnRefresh.Enabled = True
        End Try
    End Sub

    Private Sub FilterVersions(sender As Object, e As EventArgs)
        Dim filterMode = cmbSourceFilter.SelectedIndex
        Dim filteredList As New List(Of VersionEntry)

        If filterMode = 1 Then ' Mojang
            filteredList = masterVersionList.Where(Function(v) v.Source = "Mojang").ToList()
        ElseIf filterMode = 2 Then ' BMCLAPI
            filteredList = masterVersionList.Where(Function(v) v.Source = "BMCLAPI").ToList()
        Else
            ' 【优化】全部显示时，按版本号去重，合并展示为 Mojang / BMCLAPI，防止列表又乱又长
            Dim uniqueDict As New Dictionary(Of String, VersionEntry)
            For Each v In masterVersionList
                If uniqueDict.ContainsKey(v.Version) Then
                    uniqueDict(v.Version).Source = "Mojang / BMCLAPI"
                Else
                    uniqueDict(v.Version) = New VersionEntry With {.Source = v.Source, .Version = v.Version, .ReleaseTime = v.ReleaseTime}
                End If
            Next
            filteredList = uniqueDict.Values.OrderByDescending(Function(v) v.ReleaseTime).ToList()
        End If

        PopulateVersions(filteredList)
    End Sub

    Private Async Function FetchManifestVersionsAsync(manifestUrl As String, sourceName As String) As Task(Of List(Of VersionEntry))
        Dim result As New List(Of VersionEntry)
        Try
            Using cts As New Threading.CancellationTokenSource(TimeSpan.FromSeconds(10))
                Dim json = Await Http.GetStringAsync(manifestUrl, cts.Token)
                Using doc = JsonDocument.Parse(json)
                    Dim versions = doc.RootElement.GetProperty("versions")
                    For Each v In versions.EnumerateArray()
                        If v.GetProperty("type").GetString() <> "release" Then Continue For
                        Dim id = v.GetProperty("id").GetString()
                        Dim time = v.GetProperty("releaseTime").GetString()
                        result.Add(New VersionEntry With {.Source = sourceName, .Version = id, .ReleaseTime = time})
                    Next
                End Using
            End Using
        Catch
        End Try
        Return result
    End Function

    Private Sub PopulateVersions(entries As List(Of VersionEntry))
        lstVersions.BeginUpdate()
        lstVersions.Items.Clear()
        cmbVersion.Items.Clear()

        For Each entry In entries
            Dim displayTime As String = entry.ReleaseTime
            Dim parsedDate As DateTime
            If DateTime.TryParse(entry.ReleaseTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, parsedDate) Then
                displayTime = parsedDate.ToString("yyyy-MM-dd")
            End If

            Dim row As New ListViewItem(entry.Source)
            row.SubItems.Add(entry.Version)
            row.SubItems.Add("Minecraft " & entry.Version)
            row.SubItems.Add(displayTime)
            row.SubItems.Add("正式版")

            row.Tag = entry

            lstVersions.Items.Add(row)

            If Not cmbVersion.Items.Contains(entry.Version) Then
                cmbVersion.Items.Add(entry.Version)
            End If
        Next

        lstVersions.EndUpdate()
        lblLoading.Visible = False

        If lstVersions.Items.Count > 0 Then
            lstVersions.Items(0).Selected = True
            lstVersions.Items(0).Focused = True
            cmbVersion.SelectedIndex = 0
        End If
    End Sub

    Private Sub VersionSelected(sender As Object, e As EventArgs)
        If lstVersions.SelectedItems.Count = 0 Then Return
        Dim version = lstVersions.SelectedItems(0).SubItems(1).Text
        If cmbVersion.Items.Contains(version) Then
            cmbVersion.SelectedItem = version
        End If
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

        Dim finalVersionArg As String = source & "|" & version

        LauncherApi.Backend.UpdateGame(kind, finalVersionArg)
    End Sub

    Private Class VersionEntry
        Public Property Source As String
        Public Property Version As String
        Public Property ReleaseTime As String
    End Class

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
        For Each v In baseVersions
            fallback.Add(New VersionEntry With {.Source = "Mojang", .Version = v.Item1, .ReleaseTime = v.Item2})
            fallback.Add(New VersionEntry With {.Source = "BMCLAPI", .Version = v.Item1, .ReleaseTime = v.Item2})
        Next
        masterVersionList = fallback

        ' 初始化时触发一次渲染
        FilterVersions(Nothing, EventArgs.Empty)
    End Sub

End Class