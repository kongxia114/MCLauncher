Imports System.Reflection

''' <summary>构建期版本与仓库地址，自动更新和主页链接共用。</summary>
Public NotInheritable Class BuildInfo
    Public Const GitHubOwner As String = "kongxia114"
    Public Const GitHubRepository As String = "MCLauncher"
    Public Const RepositoryUrl As String = "https://github.com/" & GitHubOwner & "/" & GitHubRepository
    Public Const LatestReleaseApiUrl As String = "https://api.github.com/repos/" & GitHubOwner & "/" & GitHubRepository & "/releases/latest"
    Public Const PhpUpdateApiUrl As String = "https://www.redstonestudio.top/api/program.php?slug=mclauncher"

    Private Sub New()
    End Sub

    Public Shared ReadOnly Property Version As String
        Get
            Dim value = Assembly.GetExecutingAssembly().GetName().Version
            If value Is Nothing Then Return "0.0.0"
            Return value.Major.ToString() & "." & value.Minor.ToString() & "." & Math.Max(0, value.Build).ToString()
        End Get
    End Property

#If OFFICIAL_BUILD Then
    Public Shared ReadOnly Property DisplayName As String = "MineCraft Launcher 忘却的旋律 (经典复刻版) v" & Version
    Public Shared ReadOnly Property IsOfficialBuild As Boolean = True
#Else
    Public Shared ReadOnly Property DisplayName As String = "MineCraft Launcher 忘却的旋律 (经典复刻版) DEBUG"
    Public Shared ReadOnly Property IsOfficialBuild As Boolean = False
#End If

    Public Shared ReadOnly Property CurrentVersion As Version
        Get
            Return Assembly.GetExecutingAssembly().GetName().Version
        End Get
    End Property
End Class
