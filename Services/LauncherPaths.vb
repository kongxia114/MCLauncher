Imports System.IO

''' <summary>
''' 集中管理启动器数据目录与 .minecraft 目录。
''' MCL_DATA_DIR / MCL_MINECRAFT_DIR 可用于便携部署和自动化测试。
''' </summary>
Public NotInheritable Class LauncherPaths
    Private Sub New()
    End Sub

    Public Shared ReadOnly Property DataDirectory As String
        Get
            Return ResolveOverride("MCL_DATA_DIR",
                                   Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                                "MinecraftLauncher531"))
        End Get
    End Property

    Public Shared ReadOnly Property MinecraftDirectory As String
        Get
            Return ResolveOverride("MCL_MINECRAFT_DIR",
                                   Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                                ".minecraft"))
        End Get
    End Property

    Private Shared Function ResolveOverride(variableName As String, fallback As String) As String
        Dim value As String = Environment.GetEnvironmentVariable(variableName)
        If Not String.IsNullOrWhiteSpace(value) Then
            Return Path.GetFullPath(value)
        End If
        Return fallback
    End Function
End Class
