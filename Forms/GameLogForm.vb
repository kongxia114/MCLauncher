Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

''' <summary>独立游戏日志窗口：流式显示游戏输出，支持等级筛选、自动滚动、导出和结束进程。</summary>
Public Class GameLogForm
    Inherits LauncherDialog

    Private dgvLog As DataGridView
    Private cmbLimit As ComboBox
    Private lblFatal As Label
    Private lblError As Label
    Private lblWarn As Label
    Private lblInfo As Label
    Private lblDebug As Label
    Private chkNoise As CheckBox
    Private chkAutoScroll As CheckBox
    Private lblRunState As Label
    Private btnStop As GlassButton

    Private ReadOnly _counts(4) As Integer
    Private ReadOnly _levelVisible As Boolean() = {True, True, True, True, True}
    Private ReadOnly _entries As New List(Of LogEntry)()
    Private ReadOnly _counterLabels(4) As Label
    Private ReadOnly _counterColors(4) As Color
    Private _counterNormalFont As Font
    Private _counterHiddenFont As Font
    Private _subscribed As Boolean
    Private _pendingLevel As String = ""
    Private _pendingTimestamp As String = ""

    Private Shared ReadOnly LevelNames As String() = {"致命", "错误", "警告", "信息", "调试"}
    Private Shared ReadOnly LevelColors As Color() = {
        Color.FromArgb(176, 45, 39),
        Color.FromArgb(196, 93, 42),
        Color.FromArgb(153, 108, 18),
        Color.FromArgb(38, 108, 86),
        Color.FromArgb(86, 104, 118)
    }

    Private Shared ReadOnly NoiseFragments As String() = {
        "LWJGL", "OpenAL", "Picked up", "Created:", "Reloading ResourceManager",
        "Sound engine", "SoundEngine", "Starting up SoundSystem", "Stopping SoundSystem"
    }

    Private Class LogEntry
        Public Property Text As String = ""
        Public Property Level As Integer
    End Class

    Public Sub New()
        MyBase.New("游戏日志", New Size(940, 600))
        Opacity = 0.94
        BuildUi()
    End Sub

    Private Sub BuildUi()
        AddLabel("行数", 18, 44)
        cmbLimit = New ComboBox With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .FlatStyle = FlatStyle.Flat,
            .Font = UiDraw.UIFont(8.5F),
            .Location = New Point(55, 40),
            .Size = New Size(70, 25)
        }
        cmbLimit.Items.AddRange({"1000", "2000", "5000", "10000"})
        cmbLimit.SelectedIndex = 1
        AddHandler cmbLimit.SelectedIndexChanged, AddressOf LineLimitChanged
        Controls.Add(cmbLimit)

        lblFatal = AddCounter(0, 142)
        lblError = AddCounter(1, 212)
        lblWarn = AddCounter(2, 290)
        lblInfo = AddCounter(3, 368)
        lblDebug = AddCounter(4, 438)

        chkNoise = AddCheck("过滤噪音", 520, 40, True)
        AddHandler chkNoise.CheckedChanged, Sub(sender, e) RebuildLogView()
        chkAutoScroll = AddCheck("自动滚动", 625, 40, True)
        AddHandler chkAutoScroll.CheckedChanged, Sub(sender, e) ScrollToBottomIfNeeded()

        lblRunState = New Label With {
            .Text = "游戏未运行",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(72, 90, 105),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 80),
            .Size = New Size(520, 22),
            .AutoEllipsis = True
        }
        Controls.Add(lblRunState)

        Dim btnExport As GlassButton = AddButton("导出日志", 600, 76, 100)
        btnStop = AddButton("结束游戏进程", 710, 76, 130)
        Dim btnClear As GlassButton = AddButton("清空", 850, 76, 70)
        AddHandler btnExport.Click, AddressOf ExportLog
        AddHandler btnStop.Click, AddressOf StopGame
        AddHandler btnClear.Click, Sub(sender, e) ClearLog()

        dgvLog = New DataGridView With {
            .Location = New Point(18, 116),
            .Size = New Size(904, 430),
            .BackgroundColor = Color.White,
            .BorderStyle = BorderStyle.FixedSingle,
            .ReadOnly = True,
            .AllowUserToAddRows = False,
            .AllowUserToDeleteRows = False,
            .AllowUserToResizeRows = False,
            .RowHeadersVisible = False,
            .ColumnHeadersVisible = False,
            .MultiSelect = False,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .Font = New Font("Consolas", 9.5F, FontStyle.Regular),
            .GridColor = Color.FromArgb(216, 222, 228),
            .CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            .ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            .EnableHeadersVisualStyles = False,
            .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            .ScrollBars = ScrollBars.Both,
            .ShowCellToolTips = True,
            .ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
        }
        dgvLog.RowTemplate.Height = 22
        dgvLog.DefaultCellStyle = New DataGridViewCellStyle With {
            .BackColor = Color.White,
            .ForeColor = Color.Black,
            .SelectionBackColor = Color.FromArgb(224, 238, 248),
            .SelectionForeColor = Color.Black,
            .Padding = New Padding(4, 0, 4, 0),
            .WrapMode = DataGridViewTriState.False
        }
        Dim column As New DataGridViewTextBoxColumn With {
            .HeaderText = "",
            .Width = 3000,
            .ReadOnly = True,
            .SortMode = DataGridViewColumnSortMode.NotSortable
        }
        dgvLog.Columns.Add(column)
        Controls.Add(dgvLog)

        Dim note As New Label With {
            .Text = "游戏输出会同时写入 latest.log；关闭本窗口不会结束游戏。点击顶部等级可隐藏/显示对应日志。",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(87, 103, 117),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 556),
            .Size = New Size(760, 20)
        }
        Controls.Add(note)

        _counterNormalFont = New Font(UiDraw.UIFont(8.3F), FontStyle.Regular)
        _counterHiddenFont = New Font(UiDraw.UIFont(8.3F), FontStyle.Strikeout)
        UpdateCounters()

        AddHandler Shown, AddressOf GameLogShown
        AddHandler FormClosed, AddressOf GameLogClosed
    End Sub

    Private Sub GameLogShown(sender As Object, e As EventArgs)
        If Not _subscribed Then
            AddHandler GameLogBus.LineReceived, AddressOf GameLogLineReceived
            _subscribed = True
        End If
        For Each line In GameLogBus.GetRecentLines()
            ProcessRawLine(line, True)
        Next
        UpdateRunState()
        ScrollToBottomIfNeeded()
    End Sub

    Private Sub GameLogClosed(sender As Object, e As EventArgs)
        If _subscribed Then
            RemoveHandler GameLogBus.LineReceived, AddressOf GameLogLineReceived
            _subscribed = False
        End If
    End Sub

    Private Sub GameLogLineReceived(line As String)
        If IsDisposed Then Return
        If InvokeRequired Then
            Try
                BeginInvoke(New Action(Of String)(AddressOf AppendLineFromBus), line)
            Catch
            End Try
        Else
            AppendLineFromBus(line)
        End If
    End Sub

    Private Sub AppendLineFromBus(line As String)
        ProcessRawLine(line, True)
        UpdateRunState()
    End Sub

    Private Sub ProcessRawLine(raw As String, countLine As Boolean)
        If raw Is Nothing Then Return
        Dim line As String = raw.TrimEnd(ControlChars.Cr, ControlChars.Lf)
        If line.Length = 0 Then Return

        If line.IndexOf("<log4j:", StringComparison.OrdinalIgnoreCase) >= 0 Then
            Dim levelAttr As String = ExtractAttribute(line, "level")
            Dim timestampAttr As String = ExtractAttribute(line, "timestamp")
            If levelAttr.Length > 0 Then _pendingLevel = levelAttr
            If timestampAttr.Length > 0 Then _pendingTimestamp = timestampAttr
            Dim message As String = ExtractCData(line)
            If message.Length = 0 Then message = ExtractTagContent(line, "log4j:Message")
            If message.Length > 0 Then
                AddEntry(New LogEntry With {
                    .Text = ComposeLog4jLine(message),
                    .Level = ClassifyLevelName(_pendingLevel)
                }, countLine)
                ResetPendingXml()
            End If
            Return
        End If

        If line.IndexOf("</log4j:", StringComparison.OrdinalIgnoreCase) >= 0 Then Return
        If _pendingLevel.Length > 0 Then
            AddEntry(New LogEntry With {
                .Text = ComposeLog4jLine(line),
                .Level = ClassifyLevelName(_pendingLevel)
            }, countLine)
            ResetPendingXml()
            Return
        End If
        Dim trimmedStart As String = line.TrimStart()
        If trimmedStart.StartsWith("<", StringComparison.Ordinal) AndAlso
           line.IndexOf("log4j", StringComparison.OrdinalIgnoreCase) >= 0 Then
            Return
        End If

        AddEntry(New LogEntry With {.Text = line, .Level = ClassifyLine(line)}, countLine)
    End Sub

    Private Function ComposeLog4jLine(message As String) As String
        Dim level As String = If(String.IsNullOrWhiteSpace(_pendingLevel), "INFO", _pendingLevel.ToUpperInvariant())
        Dim time As String = FormatTimestamp(_pendingTimestamp)
        Dim prefix As String = If(time.Length > 0, "[" & time & "] ", "") & "[" & level & "] "
        Return prefix & message.Trim()
    End Function

    Private Sub ResetPendingXml()
        _pendingLevel = ""
        _pendingTimestamp = ""
    End Sub

    Private Shared Function ExtractAttribute(text As String, name As String) As String
        Dim match As Match = Regex.Match(text, "\b" & Regex.Escape(name) & "\s*=\s*""([^""]*)""",
                                         RegexOptions.IgnoreCase)
        If match.Success Then Return match.Groups(1).Value
        Return ""
    End Function

    Private Shared Function ExtractCData(text As String) As String
        Dim match As Match = Regex.Match(text, "<!\[CDATA\[(.*?)\]\]>", RegexOptions.Singleline)
        If match.Success Then Return match.Groups(1).Value.Trim()
        Return ""
    End Function

    Private Shared Function ExtractTagContent(text As String, tag As String) As String
        Dim match As Match = Regex.Match(text, "<" & Regex.Escape(tag) & "[^>]*>(.*?)</" & Regex.Escape(tag) & ">",
                                         RegexOptions.IgnoreCase Or RegexOptions.Singleline)
        If Not match.Success Then Return ""
        Return Regex.Replace(match.Groups(1).Value, "<[^>]+>", "").Trim()
    End Function

    Private Shared Function FormatTimestamp(value As String) As String
        Dim millis As Long
        If Long.TryParse(value, millis) AndAlso millis > 0 Then
            Try
                Return DateTimeOffset.FromUnixTimeMilliseconds(millis).ToLocalTime().ToString("HH:mm:ss")
            Catch
            End Try
        End If
        Return ""
    End Function

    Private Sub AddEntry(entry As LogEntry, countLine As Boolean)
        If entry Is Nothing OrElse String.IsNullOrWhiteSpace(entry.Text) Then Return
        If countLine Then
            _counts(entry.Level) += 1
            UpdateCounters()
        End If
        _entries.Add(entry)
        If IsEntryVisible(entry) Then
            dgvLog.Rows.Add(entry.Text)
        End If
        TrimStoredEntries()
        ScrollToBottomIfNeeded()
    End Sub

    Private Function IsEntryVisible(entry As LogEntry) As Boolean
        If Not _levelVisible(entry.Level) Then Return False
        If chkNoise IsNot Nothing AndAlso chkNoise.Checked AndAlso
           NoiseFragments.Any(Function(fragment) entry.Text.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0) Then
            Return False
        End If
        Return True
    End Function

    Private Sub TrimStoredEntries()
        Dim limit As Integer = SelectedLineLimit()
        While _entries.Count > limit
            Dim old As LogEntry = _entries(0)
            _entries.RemoveAt(0)
            If IsEntryVisible(old) AndAlso dgvLog.Rows.Count > 0 Then
                dgvLog.Rows.RemoveAt(0)
            End If
        End While
    End Sub

    Private Sub RebuildLogView()
        If dgvLog Is Nothing Then Return
        dgvLog.SuspendLayout()
        Try
            dgvLog.Rows.Clear()
            For Each entry In _entries
                If IsEntryVisible(entry) Then dgvLog.Rows.Add(entry.Text)
            Next
        Finally
            dgvLog.ResumeLayout()
        End Try
        ScrollToBottomIfNeeded()
    End Sub

    Private Sub ScrollToBottomIfNeeded()
        If chkAutoScroll Is Nothing OrElse Not chkAutoScroll.Checked OrElse dgvLog Is Nothing Then Return
        If dgvLog.Rows.Count = 0 Then Return
        Try
            dgvLog.FirstDisplayedScrollingRowIndex = dgvLog.Rows.Count - 1
        Catch
        End Try
    End Sub

    Private Sub UpdateCounters()
        If lblFatal Is Nothing Then Return
        For level As Integer = 0 To 4
            Dim label As Label = _counterLabels(level)
            If label Is Nothing Then Continue For
            label.Text = LevelNames(level) & " " & _counts(level).ToString()
            label.ForeColor = If(_levelVisible(level), _counterColors(level), Color.FromArgb(150, 158, 166))
            label.Font = If(_levelVisible(level), _counterNormalFont, _counterHiddenFont)
        Next
    End Sub

    Private Sub SeverityCounterClicked(sender As Object, e As EventArgs)
        Dim label As Label = TryCast(sender, Label)
        If label Is Nothing OrElse label.Tag Is Nothing Then Return
        Dim level As Integer = CInt(label.Tag)
        If level < 0 OrElse level > 4 Then Return
        _levelVisible(level) = Not _levelVisible(level)
        UpdateCounters()
        RebuildLogView()
    End Sub

    Private Sub UpdateRunState()
        If lblRunState Is Nothing Then Return
        If LauncherApi.HasRunningGame() Then
            lblRunState.Text = "游戏正在运行；可点击「结束游戏进程」强制退出。"
            lblRunState.ForeColor = Color.FromArgb(33, 107, 73)
            If btnStop IsNot Nothing Then btnStop.Enabled = True
        Else
            lblRunState.Text = "游戏未运行"
            lblRunState.ForeColor = Color.FromArgb(72, 90, 105)
            If btnStop IsNot Nothing Then btnStop.Enabled = False
        End If
    End Sub

    Public Sub ClearLog()
        If dgvLog IsNot Nothing Then dgvLog.Rows.Clear()
        _entries.Clear()
        For level As Integer = 0 To 4
            _counts(level) = 0
        Next
        ResetPendingXml()
        GameLogBus.Clear()
        UpdateCounters()
    End Sub

    Private Sub LineLimitChanged(sender As Object, e As EventArgs)
        Dim limit As Integer = SelectedLineLimit()
        If _entries.Count > limit Then
            _entries.RemoveRange(0, _entries.Count - limit)
        End If
        RebuildLogView()
    End Sub

    Private Sub ExportLog(sender As Object, e As EventArgs)
        Using dialog As New SaveFileDialog()
            dialog.Title = "导出游戏日志"
            dialog.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*"
            dialog.FileName = "MCLauncher-log-" & DateTime.Now.ToString("yyyyMMdd-HHmmss") & ".txt"
            If dialog.ShowDialog(Me) = DialogResult.OK Then
                Try
                    Dim text As String = String.Join(Environment.NewLine,
                        _entries.Where(Function(entry) IsEntryVisible(entry)).Select(Function(entry) entry.Text))
                    File.WriteAllText(dialog.FileName, text, New UTF8Encoding(False))
                Catch ex As Exception
                    MessageBox.Show(Me, "导出日志失败：" & ex.Message, "游戏日志",
                                    MessageBoxButtons.OK, MessageBoxIcon.Warning)
                End Try
            End If
        End Using
    End Sub

    Private Sub StopGame(sender As Object, e As EventArgs)
        If Not LauncherApi.HasRunningGame() Then
            MessageBox.Show(Me, "当前没有正在运行的 Minecraft 进程。", "游戏日志",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        If MessageBox.Show(Me, "确定结束当前 Minecraft 游戏进程吗？", "结束游戏进程",
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        LauncherApi.StopRunningGame()
        GameLogBus.Publish("[启动器] 已请求结束游戏进程")
    End Sub

    Private Function SelectedLineLimit() As Integer
        Dim value As Integer
        If cmbLimit IsNot Nothing AndAlso Integer.TryParse(cmbLimit.SelectedItem?.ToString(), value) Then Return Math.Max(100, value)
        Return 2000
    End Function

    Private Shared Function ClassifyLine(line As String) As Integer
        If line.IndexOf("FATAL", StringComparison.OrdinalIgnoreCase) >= 0 Then Return 0
        If line.IndexOf("ERROR", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
           line.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0 Then Return 1
        If line.IndexOf("WARN", StringComparison.OrdinalIgnoreCase) >= 0 Then Return 2
        If line.IndexOf("DEBUG", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
           line.IndexOf("TRACE", StringComparison.OrdinalIgnoreCase) >= 0 Then Return 4
        Return 3
    End Function

    Private Shared Function ClassifyLevelName(level As String) As Integer
        Select Case If(level, "").Trim().ToUpperInvariant()
            Case "FATAL" : Return 0
            Case "ERROR" : Return 1
            Case "WARN", "WARNING" : Return 2
            Case "DEBUG", "TRACE" : Return 4
            Case Else : Return 3
        End Select
    End Function

    Private Function AddLabel(text As String, x As Integer, y As Integer) As Label
        Dim label As New Label With {
            .Text = text,
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(52, 68, 82),
            .BackColor = Color.Transparent,
            .Location = New Point(x, y),
            .UseMnemonic = False
        }
        Controls.Add(label)
        Return label
    End Function

    Private Function AddCounter(level As Integer, x As Integer) As Label
        Dim label As New Label With {
            .Text = LevelNames(level) & " 0",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = LevelColors(level),
            .BackColor = Color.Transparent,
            .Location = New Point(x, 44),
            .Size = New Size(70, 20),
            .Cursor = Cursors.Hand,
            .Tag = level
        }
        AddHandler label.Click, AddressOf SeverityCounterClicked
        Controls.Add(label)
        _counterLabels(level) = label
        _counterColors(level) = LevelColors(level)
        Return label
    End Function

    Private Function AddCheck(text As String, x As Integer, y As Integer, checked As Boolean) As CheckBox
        Dim check As New CheckBox With {
            .Text = text,
            .AutoSize = True,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(44, 60, 74),
            .BackColor = Color.Transparent,
            .Location = New Point(x, y),
            .Checked = checked,
            .UseMnemonic = False
        }
        Controls.Add(check)
        Return check
    End Function

    Private Function AddButton(text As String, x As Integer, y As Integer, width As Integer) As GlassButton
        Dim button As New GlassButton With {
            .Text = text,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(33, 50, 64),
            .Location = New Point(x, y),
            .Size = New Size(width, 32),
            .FillColor = Color.FromArgb(255, 240, 247, 251),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 214, 226, 235),
            .BorderColor = Color.FromArgb(255, 149, 169, 184),
            .CornerRadius = 4
        }
        Controls.Add(button)
        Return button
    End Function
End Class
