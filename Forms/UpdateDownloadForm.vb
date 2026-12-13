Imports System.Diagnostics
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

Public Class UpdateDownloadForm
    Inherits LauncherDialog

    Private ReadOnly _update As UpdateInfo
    Private lblFileValue As Label
    Private lblSizeValue As Label
    Private lblSpeedValue As Label
    Private lblState As Label
    Private progressBar As ProgressBar
    Private _cts As CancellationTokenSource
    Private _started As Boolean
    Private _completed As Boolean
    Private _closing As Boolean
    Private _downloadedFilePath As String = ""

    Public ReadOnly Property DownloadedFilePath As String
        Get
            Return _downloadedFilePath
        End Get
    End Property

    Public Sub New(update As UpdateInfo)
        MyBase.New("下载更新", New Size(430, 238))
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
        AddLabel("文件名：", 20, 48)
        lblFileValue = AddValueLabel(_update.AssetName, 96, 48, 300)
        AddLabel("文件大小：", 20, 76)
        lblSizeValue = AddValueLabel(FormatBytes(_update.AssetSize), 96, 76, 190)
        AddLabel("下载速度：", 20, 104)
        lblSpeedValue = AddValueLabel("--", 96, 104, 180)

        Dim manual As New LinkLabel With {
            .Text = "手动下载",
            .Font = UiDraw.UIFont(8.5F),
            .AutoSize = True,
            .LinkColor = Color.FromArgb(122, 201, 255),
            .ActiveLinkColor = Color.FromArgb(205, 236, 255),
            .VisitedLinkColor = Color.FromArgb(122, 201, 255),
            .LinkBehavior = LinkBehavior.HoverUnderline,
            .BackColor = Color.Transparent,
            .Location = New Point(316, 76),
            .Cursor = Cursors.Hand
        }
        AddHandler manual.LinkClicked, AddressOf ManualDownloadClicked
        Controls.Add(manual)

        lblState = New Label With {
            .Text = "准备下载...",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(203, 227, 241),
            .BackColor = Color.Transparent,
            .Location = New Point(20, 136),
            .Size = New Size(390, 20),
            .AutoEllipsis = True
        }
        Controls.Add(lblState)

        progressBar = New ProgressBar With {
            .Location = New Point(20, 160),
            .Size = New Size(390, 20),
            .Style = ProgressBarStyle.Continuous,
            .Minimum = 0,
            .Maximum = 1000,
            .Value = 0
        }
        Controls.Add(progressBar)

        Dim btnCancel As New GlassButton With {
            .Text = "取消",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(226, 240, 249),
            .Location = New Point(314, 192),
            .Size = New Size(96, 30),
            .FillColor = Color.FromArgb(190, 30, 65, 93),
            .HoverFillColor = Color.FromArgb(220, 44, 85, 116),
            .PressedFillColor = Color.FromArgb(230, 21, 55, 81),
            .BorderColor = Color.FromArgb(180, 118, 166, 197),
            .CornerRadius = 4
        }
        Controls.Add(btnCancel)
        AddHandler btnCancel.Click, Sub(sender, e) Close()

        AddHandler Shown, AddressOf DownloadFormShown
        AddHandler FormClosing, AddressOf DownloadFormClosing
    End Sub

    Private Function AddLabel(text As String, x As Integer, y As Integer) As Label
        Dim label As New Label With {
            .Text = text,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(220, 237, 247),
            .BackColor = Color.Transparent,
            .AutoSize = True,
            .Location = New Point(x, y),
            .UseMnemonic = False
        }
        Controls.Add(label)
        Return label
    End Function

    Private Function AddValueLabel(text As String, x As Integer, y As Integer, width As Integer) As Label
        Dim label As New Label With {
            .Text = text,
            .Font = UiDraw.UIFont(8.5F),
            .ForeColor = Color.FromArgb(245, 250, 253),
            .BackColor = Color.Transparent,
            .AutoSize = False,
            .AutoEllipsis = True,
            .Location = New Point(x, y),
            .Size = New Size(width, 20),
            .UseMnemonic = False
        }
        Controls.Add(label)
        Return label
    End Function

    Private Async Sub DownloadFormShown(sender As Object, e As EventArgs)
        If _started Then Return
        _started = True
        Await StartDownloadAsync(False)
    End Sub

    Private Async Function StartDownloadAsync(useProxy As Boolean) As Task
        Dim failure As Exception = Nothing
        Try
            Dim folder As String = UpdateService.CreateUpdateWorkDirectory()
            Dim destination As String = Path.Combine(folder, Path.GetFileName(_update.AssetName))
            _cts = New CancellationTokenSource()
            lblState.Text = If(useProxy, "通过代理站下载...", "正在连接 GitHub...")
            Dim reporter As New Progress(Of UpdateDownloadProgress)(AddressOf OnDownloadProgress)
            Await UpdateService.DownloadUpdateAsync(_update, destination, useProxy, reporter, _cts.Token)
            _downloadedFilePath = destination
            _completed = True
            lblState.Text = "下载完成"
            progressBar.Value = progressBar.Maximum
            DialogResult = DialogResult.OK
            Close()
            Return
        Catch ex As OperationCanceledException
            If Not _closing Then
                lblState.Text = "下载已取消"
            End If
            Return
        Catch ex As Exception
            failure = ex
        End Try

        If _closing OrElse IsDisposed Then Return
        If Not useProxy Then
            Dim answer = MessageBox.Show(Me,
                "直连下载更新失败：" & failure.Message & vbCrLf & vbCrLf &
                "网络可能不稳定，是否改用公共代理站 " & UpdateService.ProxyDisplayName & " 重试？",
                "下载更新", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
            If answer = DialogResult.Yes Then
                Await StartDownloadAsync(True)
                Return
            End If
        Else
            MessageBox.Show(Me, "代理下载也失败了，已跳过本次更新。" & vbCrLf & failure.Message,
                            "下载更新", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
        DialogResult = DialogResult.Cancel
        Close()
    End Function

    Private Sub OnDownloadProgress(value As UpdateDownloadProgress)
        If IsDisposed Then Return
        If value.TotalBytes > 0 Then
            Dim ratio As Double = Math.Min(1.0, value.BytesReceived / CDbl(value.TotalBytes))
            progressBar.Value = CInt(Math.Round(ratio * progressBar.Maximum))
            lblSizeValue.Text = FormatBytes(value.TotalBytes)
            lblState.Text = "正在下载... " & CInt(Math.Round(ratio * 100)) & "%"
        Else
            lblSizeValue.Text = FormatBytes(value.BytesReceived)
            lblState.Text = "正在下载... " & FormatBytes(value.BytesReceived)
        End If
        lblSpeedValue.Text = FormatBytes(CLng(Math.Max(0, value.BytesPerSecond))) & "/s"
    End Sub

    Private Sub ManualDownloadClicked(sender As Object, e As LinkLabelLinkClickedEventArgs)
        Dim url As String = If(String.IsNullOrWhiteSpace(_update.ReleaseUrl), _update.AssetUrl, _update.ReleaseUrl)
        Try
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch
        End Try
    End Sub

    Private Sub DownloadFormClosing(sender As Object, e As FormClosingEventArgs)
        _closing = True
        Try
            _cts?.Cancel()
        Catch
        End Try
    End Sub

    Private Shared Function FormatBytes(value As Long) As String
        If value <= 0 Then Return "未知"
        If value >= 1024L * 1024L * 1024L Then Return (value / 1024.0 / 1024.0 / 1024.0).ToString("0.00") & " GB"
        If value >= 1024L * 1024L Then Return (value / 1024.0 / 1024.0).ToString("0.00") & " MB"
        If value >= 1024L Then Return (value / 1024.0).ToString("0.0") & " KB"
        Return value.ToString() & " B"
    End Function
End Class
