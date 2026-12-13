Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Windows.Forms

''' <summary>独立游戏日志窗口：流式显示游戏输出，支持过滤、自动滚动、导出和结束进程。</summary>
Public Class GameLogForm
    Inherits LauncherDialog

    Private rtbLog As RichTextBox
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
    Private _fatalCount As Integer
    Private _errorCount As Integer
    Private _warnCount As Integer
    Private _infoCount As Integer
    Private _debugCount As Integer
    Private _displayedLines As Integer
    Private _subscribed As Boolean

    Private Shared ReadOnly NoiseFragments As String() = {
        "LWJGL", "OpenAL", "Picked up", "Created:", "Reloading ResourceManager",
        "Sound engine", "SoundEngine", "Starting up SoundSystem", "Stopping SoundSystem"
    }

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

        lblFatal = AddCounter("致命", 142, Color.FromArgb(176, 45, 39))
        lblError = AddCounter("错误", 212, Color.FromArgb(196, 93, 42))
        lblWarn = AddCounter("警告", 290, Color.FromArgb(153, 108, 18))
        lblInfo = AddCounter("信息", 368, Color.FromArgb(38, 108, 86))
        lblDebug = AddCounter("调试", 438, Color.FromArgb(86, 104, 118))

        chkNoise = AddCheck("过滤噪音", 520, 40, True)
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

        rtbLog = New RichTextBox With {
            .Location = New Point(18, 116),
            .Size = New Size(904, 430),
            .BackColor = Color.FromArgb(24, 31, 38),
            .ForeColor = Color.FromArgb(220, 230, 237),
            .Font = New Font("Consolas", 9.5F, FontStyle.Regular),
            .BorderStyle = BorderStyle.FixedSingle,
            .ReadOnly = True,
            .WordWrap = False,
            .DetectUrls = False,
            .ScrollBars = RichTextBoxScrollBars.Vertical,
            .HideSelection = False
        }
        Controls.Add(rtbLog)

        Dim note As New Label With {
            .Text = "游戏输出会同时写入 latest.log；关闭本窗口不会结束游戏。",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(87, 103, 117),
            .BackColor = Color.Transparent,
            .Location = New Point(18, 556),
            .Size = New Size(600, 20)
        }
        Controls.Add(note)

        AddHandler Shown, AddressOf GameLogShown
        AddHandler FormClosed, AddressOf GameLogClosed
    End Sub

    Private Sub GameLogShown(sender As Object, e As EventArgs)
        If Not _subscribed Then
            AddHandler GameLogBus.LineReceived, AddressOf GameLogLineReceived
            _subscribed = True
        End If
        For Each line In GameLogBus.GetRecentLines()
            AppendLine(line, True)
        Next
        UpdateRunState()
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
        AppendLine(line, True)
        UpdateRunState()
    End Sub

    Private Sub AppendLine(line As String, countLine As Boolean)
        If line Is Nothing Then Return
        Dim level As Integer = ClassifyLine(line)
        If countLine Then
            Select Case level
                Case 0 : _fatalCount += 1
                Case 1 : _errorCount += 1
                Case 2 : _warnCount += 1
                Case 3 : _debugCount += 1
                Case Else : _infoCount += 1
            End Select
            UpdateCounters()
        End If

        If chkNoise.Checked AndAlso NoiseFragments.Any(Function(fragment) line.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0) Then
            Return
        End If

        rtbLog.SelectionStart = rtbLog.TextLength
        rtbLog.SelectionLength = 0
        rtbLog.SelectionColor = LineColor(level)
        rtbLog.AppendText(line & Environment.NewLine)
        _displayedLines += 1
        TrimDisplayedLines()
        ScrollToBottomIfNeeded()
    End Sub

    Private Sub TrimDisplayedLines()
        Dim limit As Integer = SelectedLineLimit()
        If _displayedLines <= limit Then Return
        Dim removeCount As Integer = _displayedLines - limit
        Dim cut As Integer = rtbLog.GetFirstCharIndexFromLine(removeCount)
        If cut > 0 Then
            rtbLog.Select(0, cut)
            rtbLog.SelectedText = ""
            _displayedLines -= removeCount
        End If
    End Sub

    Private Sub ScrollToBottomIfNeeded()
        If chkAutoScroll Is Nothing OrElse Not chkAutoScroll.Checked OrElse rtbLog Is Nothing Then Return
        rtbLog.SelectionStart = rtbLog.TextLength
        rtbLog.SelectionLength = 0
        rtbLog.ScrollToCaret()
    End Sub

    Private Sub UpdateCounters()
        If lblFatal Is Nothing Then Return
        lblFatal.Text = "致命 " & _fatalCount.ToString()
        lblError.Text = "错误 " & _errorCount.ToString()
        lblWarn.Text = "警告 " & _warnCount.ToString()
        lblInfo.Text = "信息 " & _infoCount.ToString()
        lblDebug.Text = "调试 " & _debugCount.ToString()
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
        If rtbLog IsNot Nothing Then rtbLog.Clear()
        _fatalCount = 0
        _errorCount = 0
        _warnCount = 0
        _infoCount = 0
        _debugCount = 0
        _displayedLines = 0
        GameLogBus.Clear()
        UpdateCounters()
    End Sub

    Private Sub LineLimitChanged(sender As Object, e As EventArgs)
        TrimDisplayedLines()
    End Sub

    Private Sub ExportLog(sender As Object, e As EventArgs)
        Using dialog As New SaveFileDialog()
            dialog.Title = "导出游戏日志"
            dialog.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*"
            dialog.FileName = "MCLauncher-log-" & DateTime.Now.ToString("yyyyMMdd-HHmmss") & ".txt"
            If dialog.ShowDialog(Me) = DialogResult.OK Then
                Try
                    File.WriteAllText(dialog.FileName, rtbLog.Text, New UTF8Encoding(False))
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
           line.IndexOf("TRACE", StringComparison.OrdinalIgnoreCase) >= 0 Then Return 3
        Return 4
    End Function

    Private Shared Function LineColor(level As Integer) As Color
        Select Case level
            Case 0 : Return Color.FromArgb(255, 126, 120)
            Case 1 : Return Color.FromArgb(255, 158, 112)
            Case 2 : Return Color.FromArgb(245, 207, 113)
            Case 3 : Return Color.FromArgb(151, 171, 187)
            Case Else : Return Color.FromArgb(220, 230, 237)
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

    Private Function AddCounter(title As String, x As Integer, color As Color) As Label
        Dim label As New Label With {
            .Text = title & " 0",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = color,
            .BackColor = Color.Transparent,
            .Location = New Point(x, 44),
            .Size = New Size(70, 20)
        }
        Controls.Add(label)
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
