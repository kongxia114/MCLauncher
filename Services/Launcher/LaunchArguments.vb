Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.RegularExpressions

Friend Class LaunchCommand
    Public Property JavaPath As String = ""
    Public Property WorkingDirectory As String = ""
    Public Property Arguments As New List(Of String)
End Class

''' <summary>把版本 JSON 参数模板、账户、路径和 authlib-injector 组装成最终 Java 命令。</summary>
Friend NotInheritable Class LaunchArguments
    Private Sub New()
    End Sub

    Public Shared Function Build(version As ResolvedVersion, account As LittleSkinAccount, memoryMb As Integer,
                                 gameDirectory As String, assetsDirectory As String, assetIndexName As String,
                                 classPath As String, nativesDirectory As String, loggingPath As String,
                                 authlib As AuthlibInjection, javaPath As String,
                                 Optional offline As Boolean = False) As LaunchCommand
        Dim env As LaunchEnvironment = LaunchEnvironment.Current
        Dim classPathValue As String = classPath
        Dim accessToken As String = If(offline, "0", account.AccessToken)
        Dim userType As String = If(offline, "legacy", "mojang")
        Dim placeholders As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"${auth_player_name}", account.Name},
            {"${version_name}", version.Id},
            {"${game_directory}", gameDirectory},
            {"${assets_root}", assetsDirectory},
            {"${game_assets}", assetsDirectory},
            {"${assets_index_name}", assetIndexName},
            {"${auth_uuid}", account.Uuid.Replace("-", "")},
            {"${auth_access_token}", accessToken},
            {"${auth_session}", "token:" & accessToken & ":" & account.Uuid.Replace("-", "")},
            {"${user_type}", userType},
            {"${version_type}", version.Type},
            {"${user_properties}", "{}"},
            {"${natives_directory}", nativesDirectory},
            {"${launcher_name}", "MCLauncher"},
            {"${launcher_version}", BuildInfo.Version},
            {"${classpath}", classPathValue},
            {"${classpath_separator}", Path.PathSeparator.ToString()},
            {"${library_directory}", Path.Combine(LauncherApi.MinecraftDirectory, "libraries")},
            {"${clientid}", ""},
            {"${auth_xuid}", ""},
            {"${resolution_width}", ""},
            {"${resolution_height}", ""}
        }

        Dim arguments As New List(Of String)
        Dim memory As Integer = Math.Max(512, memoryMb)
        arguments.Add("-Xms512M")
        arguments.Add("-Xmx" & memory.ToString() & "M")
        arguments.Add("-Dminecraft.launcher.brand=MCLauncher")
        arguments.Add("-Dminecraft.launcher.version=" & BuildInfo.Version)
        arguments.Add("-Dlog4j2.formatMsgNoLookups=true")
        If Not offline AndAlso authlib IsNot Nothing Then
            arguments.Add("-javaagent:" & authlib.JarPath & "=" & authlib.ApiRoot)
            If Not String.IsNullOrWhiteSpace(authlib.PrefetchedMetadata) Then
                arguments.Add("-Dauthlibinjector.yggdrasil.prefetched=" & authlib.PrefetchedMetadata)
            End If
        End If
        If Not String.IsNullOrWhiteSpace(loggingPath) Then
            Dim loggingArgument As String = If(String.IsNullOrWhiteSpace(version.LoggingArgument),
                                               "-Dlog4j.configurationFile=${path}", version.LoggingArgument)
            arguments.Add(ReplacePlaceholders(loggingArgument, placeholders, loggingPath))
        End If

        Dim hasClassPathArgument As Boolean = False
        Dim hasLibraryPath As Boolean = False
        For Each spec In version.JvmArguments
            If Not spec.IsAllowed(env) Then Continue For
            For Each rawValue In spec.Values
                Dim value As String = ReplacePlaceholders(rawValue, placeholders, "")
                If value = "-cp" OrElse value = "-classpath" Then hasClassPathArgument = True
                If value.StartsWith("-Djava.library.path=", StringComparison.Ordinal) Then hasLibraryPath = True
                arguments.Add(value)
            Next
        Next
        If Not hasLibraryPath Then arguments.Add("-Djava.library.path=" & nativesDirectory)
        If Not hasClassPathArgument Then
            arguments.Add("-cp")
            arguments.Add(classPathValue)
        End If

        arguments.Add(version.MainClass)

        Dim gameArguments As New List(Of String)
        For Each spec In version.GameArguments
            If Not spec.IsAllowed(env) Then Continue For
            For Each rawValue In spec.Values
                gameArguments.Add(ReplacePlaceholders(rawValue, placeholders, ""))
            Next
        Next

        If gameArguments.Count = 0 Then
            If Not String.IsNullOrWhiteSpace(version.LegacyArguments) Then
                For Each token In SplitLegacyArguments(version.LegacyArguments)
                    gameArguments.Add(ReplacePlaceholders(token, placeholders, ""))
                Next
            Else
                gameArguments.AddRange(DefaultGameArguments(placeholders))
            End If
        End If

        arguments.AddRange(gameArguments)
        Return New LaunchCommand With {
            .JavaPath = javaPath,
            .WorkingDirectory = gameDirectory,
            .Arguments = arguments
        }
    End Function

    Private Shared Function ReplacePlaceholders(value As String, placeholders As Dictionary(Of String, String),
                                                loggingPath As String) As String
        Dim result As String = value
        For Each pair In placeholders
            result = result.Replace(pair.Key, pair.Value)
        Next
        result = result.Replace("${path}", loggingPath)
        If result.Contains("${") Then
            Dim unknown = Regex.Match(result, "\$\{[^}]+\}")
            If unknown.Success Then
                Throw New InvalidOperationException("无法解析启动参数占位符：" & unknown.Value)
            End If
        End If
        Return result
    End Function

    Private Shared Function DefaultGameArguments(placeholders As Dictionary(Of String, String)) As List(Of String)
        Dim result As New List(Of String) From {
            "--username", placeholders("${auth_player_name}"),
            "--version", placeholders("${version_name}"),
            "--gameDir", placeholders("${game_directory}"),
            "--assetsDir", placeholders("${assets_root}"),
            "--assetIndex", placeholders("${assets_index_name}"),
            "--uuid", placeholders("${auth_uuid}"),
            "--accessToken", placeholders("${auth_access_token}"),
            "--userType", placeholders("${user_type}"),
            "--versionType", placeholders("${version_type}")
        }
        Return result
    End Function

    Private Shared Function SplitLegacyArguments(value As String) As List(Of String)
        Dim result As New List(Of String)()
        If String.IsNullOrWhiteSpace(value) Then Return result
        Dim current As New StringBuilder()
        Dim inQuotes As Boolean = False
        For Each ch In value
            If ch = """"c Then
                inQuotes = Not inQuotes
            ElseIf Char.IsWhiteSpace(ch) AndAlso Not inQuotes Then
                If current.Length > 0 Then
                    result.Add(current.ToString())
                    current.Clear()
                End If
            Else
                current.Append(ch)
            End If
        Next
        If current.Length > 0 Then result.Add(current.ToString())
        Return result
    End Function
End Class
