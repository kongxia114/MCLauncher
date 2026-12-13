Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Threading.Tasks
Imports System.Windows.Forms

Public Class LauncherSettings
    Public Property GameName As String = "123"
    Public Property Password As String = ""
    Public Property OnlineLogin As Boolean
    Public Property AutoMemory As Boolean = True
    Public Property MemoryMb As Integer = 1024
    Public Property RandomSkin As Boolean = True
    Public Property JavaPath As String = "C:\Program Files\Java\jre1.8.0_401\bin\java.exe"
    Public Property SaveToVersion As Boolean
    Public Property DebugMode As Boolean
End Class

''' <summary>游戏启动/更新后端接口。后续可替换为其他启动核心。</summary>
Public Interface IGameLauncher
    Function GetVersions() As IReadOnlyList(Of String)
    Function LaunchAsync(version As String, progress As IProgress(Of String)) As Task
    Sub UpdateGame(kind As String, version As String)
    Sub UpdateSounds()
End Interface

Public NotInheritable Class LauncherApi
    Private Sub New()
    End Sub

    Public Shared Property Backend As IGameLauncher = New MinecraftGameLauncher()
    Public Shared ReadOnly Property Auth As New LittleSkinAuthService()
    Public Shared Property CurrentAccount As LittleSkinAccount

    Private Shared ReadOnly RunningProcesses As New List(Of Process)
    Private Shared ReadOnly RunningProcessGate As New Object()

    Private Shared ReadOnly SettingsFile As String =
        Path.Combine(LauncherPaths.DataDirectory, "settings.json")

    Public Shared Function LoadSettings() As LauncherSettings
        Try
            If File.Exists(SettingsFile) Then
                Dim loaded = JsonSerializer.Deserialize(Of LauncherSettings)(File.ReadAllText(SettingsFile))
                If loaded IsNot Nothing Then Return loaded
            End If
        Catch
            ' 配置损坏时回退到默认值，不阻止启动器打开。
        End Try
        Return New LauncherSettings()
    End Function

    Public Shared Function SaveSettings(settings As LauncherSettings) As Boolean
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile))
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(settings, New JsonSerializerOptions With {.WriteIndented = True}))
            Return True
        Catch ex As Exception
            MessageBox.Show("保存设置失败：" & ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error)
            Return False
        End Try
    End Function

    Public Shared Function DetectJava() As String
        Dim candidates As New List(Of String)
        Dim javaHome As String = Environment.GetEnvironmentVariable("JAVA_HOME")
        If Not String.IsNullOrWhiteSpace(javaHome) Then
            candidates.Add(Path.Combine(javaHome, "bin", "java.exe"))
        End If

        Dim roots = {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Java"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Eclipse Adoptium"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Java")
        }
        For Each root In roots
            Try
                If Directory.Exists(root) Then
                    candidates.AddRange(Directory.GetDirectories(root).Select(Function(d) Path.Combine(d, "bin", "java.exe")))
                End If
            Catch
            End Try
        Next

        Return candidates.FirstOrDefault(Function(p) File.Exists(p))
    End Function

    Public Shared ReadOnly Property MinecraftDirectory As String
        Get
            Return LauncherPaths.MinecraftDirectory
        End Get
    End Property

    Public Shared Sub RestoreAccount()
        If CurrentAccount IsNot Nothing Then Return
        Dim saved = AccountStore.Load()
        If saved IsNot Nothing AndAlso saved.IsValid Then CurrentAccount = saved
    End Sub

    Public Shared Sub SetAccount(account As LittleSkinAccount)
        CurrentAccount = account
        If account IsNot Nothing AndAlso account.IsValid Then
            AccountStore.Save(account)
        Else
            AccountStore.Clear()
        End If
    End Sub

    Public Shared Sub SignOut()
        CurrentAccount = Nothing
        AccountStore.Clear()
    End Sub

    Public Shared Sub RegisterRunningProcess(process As Process)
        SyncLock RunningProcessGate
            RunningProcesses.Add(process)
        End SyncLock
    End Sub

    Public Shared Sub UnregisterRunningProcess(process As Process)
        SyncLock RunningProcessGate
            RunningProcesses.Remove(process)
        End SyncLock
        process.Dispose()
    End Sub
End Class
