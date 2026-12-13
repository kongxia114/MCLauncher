Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Text
Imports System.Threading.Tasks
Imports System.Windows.Forms

Friend Class AuthenticationRequiredException
    Inherits Exception

    Public Sub New(message As String)
        MyBase.New(message)
    End Sub
End Class

''' <summary>启动已安装的 Minecraft 版本。基础模式依赖本地版本 JSON / 资源，缺失的库会自动补全。</summary>
Friend Class MinecraftGameLauncher
    Implements IGameLauncher

    Public Function GetVersions() As IReadOnlyList(Of String) Implements IGameLauncher.GetVersions
        Return GetInstalledVersions(LauncherApi.MinecraftDirectory)
    End Function

    Public Shared Function GetInstalledVersions(minecraftRoot As String) As IReadOnlyList(Of String)
        Dim versionsDir As String = Path.Combine(minecraftRoot, "versions")
        If Not Directory.Exists(versionsDir) Then Return Array.Empty(Of String)()
        Dim versions As New List(Of String)()
        Try
            For Each folder In Directory.GetDirectories(versionsDir)
                Dim id As String = Path.GetFileName(folder)
                If File.Exists(Path.Combine(folder, id & ".json")) Then versions.Add(id)
            Next
        Catch
        End Try
        Return VersionIdComparer.SortNewestFirst(versions)
    End Function

    Public Async Function LaunchAsync(versionId As String, progress As IProgress(Of String)) As Task Implements IGameLauncher.LaunchAsync
        If progress Is Nothing Then progress = New Progress(Of String)()
        If LauncherApi.HasRunningGame() Then
            Throw New InvalidOperationException("已有 Minecraft 进程正在运行，请退出当前游戏后再启动。")
        End If

        Dim settings As LauncherSettings = LauncherApi.LoadSettings()
        Dim useAccountLogin As Boolean = settings.UseAccountLogin
        Dim account As LittleSkinAccount
        If useAccountLogin Then
            account = LauncherApi.CurrentAccount
            If account Is Nothing OrElse Not account.IsValid Then
                Throw New AuthenticationRequiredException("请先登录 LittleSkin 账号，或在设置中取消「使用 LittleSkin 账号登录」。")
            End If
        Else
            account = OfflineProfile.Create(settings.GameName)
            progress.Report("使用离线登录：" & account.Name & "（" & account.Uuid & "）")
        End If

        Dim root As String = LauncherApi.MinecraftDirectory
        progress.Report("正在读取版本 " & versionId & "...")
        Dim version As ResolvedVersion = VersionResolver.Resolve(root, versionId)

        Dim gameDirectory As String = If(settings.SaveToVersion, version.VersionDirectory, root)
        Directory.CreateDirectory(gameDirectory)

        Dim javaPath As String = ResolveJava(settings.JavaPath)
        Dim javaInfo As JavaRuntimeInfo = Await JavaRuntimeProbe.ProbeAsync(javaPath).ConfigureAwait(False)
        If Environment.Is64BitOperatingSystem AndAlso javaInfo.Bitness = 32 Then
            Throw New InvalidOperationException("当前选择的是 32 位 Java，而系统为 64 位。请改用 64 位 Java，否则 LWJGL 原生库无法加载。")
        End If
        If version.JavaMajorDeclared AndAlso Not JavaRuntimeProbe.IsCompatible(version.JavaMajorVersion, javaInfo.MajorVersion) Then
            Throw New InvalidOperationException("版本 " & versionId & " 需要 Java " & version.JavaMajorVersion &
                                                "，当前选择的是 Java " & javaInfo.MajorVersion &
                                                "。请在设置中更换对应的 Java。")
        End If
        If javaInfo.MajorVersion > 0 Then
            progress.Report("使用 Java " & javaInfo.MajorVersion &
                            If(javaInfo.Bitness > 0, "（" & javaInfo.Bitness & " 位）", ""))
        End If

        Dim authlib As AuthlibInjection = Nothing
        If useAccountLogin Then
            authlib = Await AuthlibInjectorProvider.EnsureAsync(progress).ConfigureAwait(False)
            ' authlib-injector 会用 LittleSkin profile 的 textures 自动加载角色皮肤。
            Await LauncherApi.Auth.RefreshSkinAsync(account).ConfigureAwait(False)
            If Not String.IsNullOrWhiteSpace(account.SkinUrl) Then
                progress.Report("已同步 LittleSkin 角色皮肤")
            End If
        End If

        Dim libraries As LibraryPreparationResult =
            Await LibraryResolver.PrepareAsync(root, version, progress).ConfigureAwait(False)
        Dim assets As AssetPreparationResult =
            Await AssetManager.PrepareAsync(root, version, progress).ConfigureAwait(False)
        Dim clientJar As String = Await EnsureClientJarAsync(root, version, progress).ConfigureAwait(False)

        Dim classPathItems As New List(Of String)(libraries.ClassPath)
        If Not classPathItems.Any(Function(item) String.Equals(Path.GetFullPath(item), Path.GetFullPath(clientJar),
                                                              StringComparison.OrdinalIgnoreCase)) Then
            classPathItems.Add(clientJar)
        End If
        Dim classPath As String = String.Join(Path.PathSeparator.ToString(), classPathItems)

        Dim memoryMb As Integer = EffectiveMemoryMb(settings, javaInfo.Bitness)
        Dim command As LaunchCommand = LaunchArguments.Build(version, account, memoryMb, gameDirectory,
                                                             assets.AssetsDirectory, assets.AssetIndexId,
                                                             classPath, libraries.NativesDirectory,
                                                             assets.LoggingConfigurationPath, authlib, javaPath,
                                                             offline:=Not useAccountLogin)
        TrimOptionalArguments(command)
        EnsureCommandLineLength(command)
        StartGame(command, version, account)
        progress.Report("Minecraft " & versionId & " 已启动")
    End Function

    Public Sub UpdateGame(kind As String, version As String) Implements IGameLauncher.UpdateGame
        MessageBox.Show("下载接口尚未实现。" & vbCrLf & "类型：" & kind & vbCrLf & "版本：" & version,
                        "更新游戏", MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub

    Public Sub UpdateSounds() Implements IGameLauncher.UpdateSounds
        MessageBox.Show("文件补全接口尚未实现。", "补全文件", MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub

    Private Shared Function ResolveJava(configuredPath As String) As String
        Dim javaPath As String = configuredPath
        If String.IsNullOrWhiteSpace(javaPath) OrElse Not File.Exists(javaPath) Then
            javaPath = LauncherApi.DetectJava()
        End If
        If String.IsNullOrWhiteSpace(javaPath) OrElse Not File.Exists(javaPath) Then
            Throw New InvalidOperationException("未找到 Java。请在设置中指定有效的 java.exe 路径。")
        End If
        ' 使用 java.exe 便于捕获游戏日志；CreateNoWindow 不会弹出控制台。
        If String.Equals(Path.GetFileName(javaPath), "javaw.exe", StringComparison.OrdinalIgnoreCase) Then
            Dim consoleJava As String = Path.Combine(Path.GetDirectoryName(javaPath), "java.exe")
            If File.Exists(consoleJava) Then javaPath = consoleJava
        End If
        Return javaPath
    End Function

    Private Shared Async Function EnsureClientJarAsync(root As String, version As ResolvedVersion,
                                                       progress As IProgress(Of String)) As Task(Of String)
        Dim requestedJar As String = Path.Combine(version.VersionDirectory, version.Id & ".jar")
        If File.Exists(requestedJar) Then Return requestedJar

        Dim jarId As String = version.JarId
        If String.IsNullOrWhiteSpace(jarId) Then jarId = version.Id
        If jarId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse jarId.Contains("\") OrElse jarId.Contains("/") Then
            Throw New InvalidOperationException("版本 JSON 中的 jar 字段无效。")
        End If
        Dim inheritedJar As String = Path.Combine(root, "versions", jarId, jarId & ".jar")
        If File.Exists(inheritedJar) Then Return inheritedJar

        If version.Client Is Nothing OrElse String.IsNullOrWhiteSpace(version.Client.Url) Then
            Throw New FileNotFoundException("未找到客户端 jar：" & requestedJar)
        End If
        Directory.CreateDirectory(Path.GetDirectoryName(inheritedJar))
        Await DownloadHelper.EnsureFileAsync(version.Client.Url, inheritedJar, version.Client.Sha1,
                                             version.Client.Size, progress, "客户端 " & jarId).ConfigureAwait(False)
        Return inheritedJar
    End Function

    Private Shared Function EffectiveMemoryMb(settings As LauncherSettings, javaBitness As Integer) As Integer
        Dim maximum As Integer = If(javaBitness = 32, 1200, 65536)
        If Not settings.AutoMemory Then Return Math.Min(maximum, Math.Max(512, settings.MemoryMb))
        Try
            Dim totalMb As Long = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes \ (1024L * 1024L)
            Dim automatic As Integer = CInt(Math.Min(8192L, Math.Max(1024L, totalMb \ 4L)))
            Return Math.Min(maximum, Math.Max(512, automatic))
        Catch
            Return Math.Min(maximum, Math.Max(512, settings.MemoryMb))
        End Try
    End Function

    Private Shared Sub TrimOptionalArguments(command As LaunchCommand)
        Dim estimated As Integer = command.JavaPath.Length + command.Arguments.Sum(Function(value) value.Length + 3)
        If estimated <= 28000 Then Return
        For i As Integer = command.Arguments.Count - 1 To 0 Step -1
            If command.Arguments(i).StartsWith("-Dauthlibinjector.yggdrasil.prefetched=", StringComparison.Ordinal) Then
                command.Arguments.RemoveAt(i)
                Return
            End If
        Next
    End Sub

    Private Shared Sub EnsureCommandLineLength(command As LaunchCommand)
        Dim length As Integer = command.JavaPath.Length + command.Arguments.Sum(Function(value) value.Length + 3)
        If length > 30000 Then
            Throw New InvalidOperationException("启动参数过长，无法在 Windows 命令行中启动。请减少模组或库数量。")
        End If
    End Sub

    Private Shared Sub StartGame(command As LaunchCommand, version As ResolvedVersion, account As LittleSkinAccount)
        Dim logDirectory As String = Path.Combine(LauncherPaths.DataDirectory, "logs")
        Directory.CreateDirectory(logDirectory)
        Dim logPath As String = Path.Combine(logDirectory, "latest.log")
        Dim displayCommand As String = FormatCommand(command, account.AccessToken)
        Dim writer As New StreamWriter(logPath, False, New UTF8Encoding(False)) With {.AutoFlush = True}
        writer.WriteLine("[" & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & "] Minecraft 启动")
        writer.WriteLine("版本: " & version.Id)
        writer.WriteLine("命令: " & displayCommand)
        writer.WriteLine(New String("-"c, 72))

        Dim info As New ProcessStartInfo With {
            .FileName = command.JavaPath,
            .WorkingDirectory = command.WorkingDirectory,
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True
        }
        ' 不继承可能改变类路径或注入额外 JVM 参数的全局环境变量。
        For Each variableName In {"CLASSPATH", "JAVA_TOOL_OPTIONS", "_JAVA_OPTIONS", "JDK_JAVA_OPTIONS"}
            If info.Environment.ContainsKey(variableName) Then info.Environment.Remove(variableName)
        Next
        For Each argument In command.Arguments
            info.ArgumentList.Add(argument)
        Next

        Dim process As New Process With {.StartInfo = info, .EnableRaisingEvents = True}
        Dim gate As New Object()
        AddHandler process.OutputDataReceived,
            Sub(sender, e)
                If e.Data IsNot Nothing Then AppendGameLog(writer, gate, RedactLogLine(e.Data, account.AccessToken))
            End Sub
        AddHandler process.ErrorDataReceived,
            Sub(sender, e)
                If e.Data IsNot Nothing Then AppendGameLog(writer, gate, RedactLogLine(e.Data, account.AccessToken))
            End Sub
        AddHandler process.Exited,
            Sub(sender, e)
                SyncLock gate
                    Try
                        writer.WriteLine("游戏进程已退出，退出码 " & process.ExitCode.ToString())
                        writer.Dispose()
                    Catch
                    End Try
                End SyncLock
                LauncherApi.UnregisterRunningProcess(process)
            End Sub

        Try
            process.Start()
            LauncherApi.RegisterRunningProcess(process)
            process.BeginOutputReadLine()
            process.BeginErrorReadLine()
        Catch
            writer.Dispose()
            process.Dispose()
            Throw
        End Try
    End Sub

    Private Shared Sub AppendGameLog(writer As StreamWriter, gate As Object, line As String)
        SyncLock gate
            Try
                writer.WriteLine(line)
            Catch
            End Try
        End SyncLock
    End Sub

    Private Shared Function FormatCommand(command As LaunchCommand, accessToken As String) As String
        Dim redactToken As Boolean = ShouldRedactToken(accessToken)
        Dim safe As New List(Of String)()
        For Each argument In command.Arguments
            Dim safeArgument As String = argument
            If redactToken Then
                safeArgument = safeArgument.Replace(accessToken, "<access-token>")
            End If
            If safeArgument.StartsWith("-Dauthlibinjector.yggdrasil.prefetched=", StringComparison.Ordinal) Then
                safe.Add("-Dauthlibinjector.yggdrasil.prefetched=<metadata>")
            ElseIf safeArgument.Contains(" ") OrElse safeArgument.Contains("""") Then
                safe.Add("""" & safeArgument.Replace("""", "\""") & """")
            Else
                safe.Add(safeArgument)
            End If
        Next
        Dim result As String = """" & command.JavaPath & """ " & String.Join(" ", safe)
        If redactToken Then result = result.Replace(accessToken, "<access-token>")
        Return result
    End Function

    Private Shared Function RedactLogLine(line As String, accessToken As String) As String
        If Not ShouldRedactToken(accessToken) Then Return line
        Return line.Replace(accessToken, "<access-token>")
    End Function

    Private Shared Function ShouldRedactToken(token As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(token) AndAlso token.Length >= 8 AndAlso token <> "0"
    End Function
End Class
