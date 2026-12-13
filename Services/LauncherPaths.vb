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
            Return ResolveMinecraftDirectory("")
        End Get
    End Property

    ''' <summary>优先使用 MCL_MINECRAFT_DIR，其次使用设置中的自定义目录，最后回退到默认 .minecraft。</summary>
    Public Shared Function ResolveMinecraftDirectory(configuredRoot As String) As String
        Dim overrideValue As String = Environment.GetEnvironmentVariable("MCL_MINECRAFT_DIR")
        If Not String.IsNullOrWhiteSpace(overrideValue) Then
            Try
                Return Path.GetFullPath(overrideValue)
            Catch
            End Try
        End If
        If Not String.IsNullOrWhiteSpace(configuredRoot) Then
            Try
                Return Path.GetFullPath(configuredRoot)
            Catch
            End Try
        End If
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft")
    End Function

    Private Shared Function ResolveOverride(variableName As String, fallback As String) As String
        Dim value As String = Environment.GetEnvironmentVariable(variableName)
        If Not String.IsNullOrWhiteSpace(value) Then
            Try
                Return Path.GetFullPath(value)
            Catch
            End Try
        End If
        Return fallback
    End Function
End Class
