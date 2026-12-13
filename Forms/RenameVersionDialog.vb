Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

Public Class RenameVersionDialog
    Inherits LauncherDialog

    Private ReadOnly _oldId As String
    Private ReadOnly _minecraftRoot As String
    Private txtNewName As TextBox
    Private lblError As Label
    Private btnDone As GlassButton
    Private _newVersionName As String = ""

    Public ReadOnly Property NewVersionName As String
        Get
            Return _newVersionName
        End Get
    End Property

    Public Sub New(oldId As String, minecraftRoot As String)
        MyBase.New("重命名版本", New Size(460, 250))
        _oldId = oldId
        _minecraftRoot = minecraftRoot
        BuildUi()
    End Sub

    Private Sub BuildUi()
        Dim intro As New Label With {
            .Text = "将版本「" & _oldId & "」重命名为：",
            .AutoSize = False,
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(42, 59, 74),
            .BackColor = Color.Transparent,
            .Location = New Point(22, 42),
            .Size = New Size(416, 24)
        }
        Controls.Add(intro)

        txtNewName = New TextBox With {
            .Text = _oldId,
            .Font = UiDraw.UIFont(10.0F),
            .Location = New Point(22, 70),
            .Size = New Size(416, 27),
            .BorderStyle = BorderStyle.FixedSingle
        }
        Controls.Add(txtNewName)

        Dim hint As New Label With {
            .Text = "会同步重命名版本文件夹、.json 和 .jar，" & vbCrLf & "并更新其他版本的 inheritsFrom / jar 引用。",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.0F),
            .ForeColor = Color.FromArgb(83, 100, 114),
            .BackColor = Color.Transparent,
            .Location = New Point(22, 108),
            .Size = New Size(416, 36)
        }
        Controls.Add(hint)

        lblError = New Label With {
            .Text = "",
            .AutoSize = False,
            .Font = UiDraw.UIFont(8.3F),
            .ForeColor = Color.FromArgb(178, 52, 44),
            .BackColor = Color.Transparent,
            .Location = New Point(22, 153),
            .Size = New Size(416, 24)
        }
        Controls.Add(lblError)

        btnDone = New GlassButton With {
            .Text = "完成",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(34, 50, 64),
            .Location = New Point(236, 198),
            .Size = New Size(96, 32),
            .FillColor = Color.FromArgb(255, 247, 250, 252),
            .HoverFillColor = Color.FromArgb(255, 252, 254, 255),
            .PressedFillColor = Color.FromArgb(255, 218, 230, 238),
            .BorderColor = Color.FromArgb(255, 145, 165, 181),
            .CornerRadius = 4
        }
        Controls.Add(btnDone)
        AddHandler btnDone.Click, AddressOf DoneClicked

        Dim btnCancel As New GlassButton With {
            .Text = "取消",
            .Font = UiDraw.UIFont(9.0F),
            .ForeColor = Color.FromArgb(34, 50, 64),
            .Location = New Point(340, 198),
            .Size = New Size(96, 32),
            .FillColor = Color.FromArgb(255, 232, 240, 246),
            .HoverFillColor = Color.FromArgb(255, 249, 252, 254),
            .PressedFillColor = Color.FromArgb(255, 214, 226, 235),
            .BorderColor = Color.FromArgb(255, 145, 165, 181),
            .CornerRadius = 4
        }
        Controls.Add(btnCancel)
        AddHandler btnCancel.Click, Sub(sender, e) Close()

        AcceptButton = btnDone
        AddHandler Shown, Sub(sender, e)
                              txtNewName.Focus()
                              txtNewName.SelectAll()
                          End Sub
    End Sub

    Private Sub DoneClicked(sender As Object, e As EventArgs)
        Try
            Dim newId As String = VersionManager.NormalizeNewVersionId(txtNewName.Text)
            If String.Equals(newId, _oldId, StringComparison.OrdinalIgnoreCase) Then
                Throw New InvalidOperationException("新版本名不能与原版本名相同。")
            End If
            Dim newDir As String = Path.Combine(_minecraftRoot, "versions", newId)
            If Directory.Exists(newDir) Then Throw New InvalidOperationException("已存在同名版本目录。")
            _newVersionName = newId
            DialogResult = DialogResult.OK
            Close()
        Catch ex As Exception
            lblError.Text = ex.Message
            txtNewName.Focus()
        End Try
    End Sub
End Class
