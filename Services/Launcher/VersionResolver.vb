Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text.Json

''' <summary>读取并合并 versions/&lt;id&gt;/&lt;id&gt;.json，支持 inheritsFrom、规则与原生库描述。</summary>
Friend NotInheritable Class VersionResolver
    Private Sub New()
    End Sub

    Public Shared Function Resolve(minecraftRoot As String, versionId As String) As ResolvedVersion
        If Not IsValidVersionId(versionId) Then Throw New InvalidOperationException("无效的版本名称。")

        Dim versionDirectory As String = Path.Combine(minecraftRoot, "versions", versionId)
        Dim jsonPath As String = Path.Combine(versionDirectory, versionId & ".json")
        If Not File.Exists(jsonPath) Then
            Throw New FileNotFoundException("未找到版本 JSON：" & jsonPath)
        End If

        Dim documents As New List(Of JsonDocument)()
        Dim entries As New List(Of VersionEntry)()
        Try
            Dim currentId As String = versionId
            Dim visited As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            While Not String.IsNullOrWhiteSpace(currentId)
                If Not IsValidVersionId(currentId) Then Throw New InvalidOperationException("版本 JSON 包含非法的 inheritsFrom 值。")
                If Not visited.Add(currentId) Then Throw New InvalidOperationException("版本继承链存在循环：" & currentId)
                Dim currentDir As String = Path.Combine(minecraftRoot, "versions", currentId)
                Dim currentJson As String = Path.Combine(currentDir, currentId & ".json")
                If Not File.Exists(currentJson) Then
                    Throw New FileNotFoundException("缺少父版本 JSON：" & currentJson)
                End If
                Dim document = JsonDocument.Parse(File.ReadAllText(currentJson))
                documents.Add(document)
                entries.Add(New VersionEntry With {
                    .Id = currentId,
                    .Directory = currentDir,
                    .JsonPath = currentJson,
                    .Root = document.RootElement
                })
                currentId = GetString(document.RootElement, "inheritsFrom")
            End While

            Return Build(versionId, versionDirectory, jsonPath, entries)
        Finally
            For Each document In documents
                document.Dispose()
            Next
        End Try
    End Function

    Private Shared Function Build(versionId As String, versionDirectory As String, jsonPath As String,
                                  entries As List(Of VersionEntry)) As ResolvedVersion
        Dim result As New ResolvedVersion With {
            .Id = versionId,
            .VersionDirectory = versionDirectory,
            .VersionJsonPath = jsonPath
        }

        Dim explicitJarId As String = ""
        Dim jarOwnerId As String = ""
        Dim typeSet As Boolean = False

        ' entries 按“当前版本优先”的顺序保存，取第一个非空值即为最近覆盖。
        For Each entry In entries
            Dim root = entry.Root
            If String.IsNullOrWhiteSpace(result.MainClass) Then result.MainClass = GetString(root, "mainClass")
            If Not typeSet Then
                Dim t = GetString(root, "type")
                If Not String.IsNullOrWhiteSpace(t) Then
                    result.Type = t
                    typeSet = True
                End If
            End If
            If String.IsNullOrWhiteSpace(result.Assets) Then result.Assets = GetString(root, "assets")
            If String.IsNullOrWhiteSpace(explicitJarId) Then explicitJarId = GetString(root, "jar")

            If result.AssetIndex Is Nothing Then
                Dim assetIndex As JsonElement
                If root.ValueKind = JsonValueKind.Object AndAlso root.TryGetProperty("assetIndex", assetIndex) Then
                    result.AssetIndex = ReadAssetIndex(assetIndex)
                End If
            End If

            If result.Client Is Nothing Then
                Dim downloads As JsonElement
                If root.ValueKind = JsonValueKind.Object AndAlso root.TryGetProperty("downloads", downloads) Then
                    Dim client As JsonElement
                    If downloads.ValueKind = JsonValueKind.Object AndAlso downloads.TryGetProperty("client", client) Then
                        result.Client = ReadDownload(client)
                        jarOwnerId = entry.Id
                    End If
                End If
            End If

            If result.JavaMajorVersion = 0 Then
                Dim javaVersion As JsonElement
                If root.ValueKind = JsonValueKind.Object AndAlso root.TryGetProperty("javaVersion", javaVersion) Then
                    Dim major As Integer
                    If TryGetInt(javaVersion, "majorVersion", major) Then
                        result.JavaMajorVersion = major
                        result.JavaMajorDeclared = True
                    End If
                End If
            End If

            If result.LoggingFile Is Nothing Then
                Dim logging As JsonElement
                If root.ValueKind = JsonValueKind.Object AndAlso root.TryGetProperty("logging", logging) Then
                    Dim client As JsonElement
                    If logging.ValueKind = JsonValueKind.Object AndAlso logging.TryGetProperty("client", client) Then
                        result.LoggingArgument = GetString(client, "argument")
                        Dim file As JsonElement
                        If client.ValueKind = JsonValueKind.Object AndAlso client.TryGetProperty("file", file) Then
                            result.LoggingFile = ReadDownload(file)
                            If result.LoggingFile IsNot Nothing AndAlso String.IsNullOrWhiteSpace(result.LoggingFile.RelativePath) Then
                                result.LoggingFile.RelativePath = GetString(file, "id")
                            End If
                        End If
                    End If
                End If
            End If

            If String.IsNullOrWhiteSpace(result.LegacyArguments) Then
                result.LegacyArguments = GetString(root, "minecraftArguments")
            End If
        Next

        result.JarId = If(Not String.IsNullOrWhiteSpace(explicitJarId), explicitJarId,
                          If(Not String.IsNullOrWhiteSpace(jarOwnerId), jarOwnerId, versionId))
        If String.IsNullOrWhiteSpace(result.MainClass) Then Throw New InvalidOperationException("版本 JSON 缺少 mainClass。")
        If result.JavaMajorVersion = 0 Then result.JavaMajorVersion = InferJavaMajor(versionId)

        ' 合并顺序保持父版本在前、子版本在后；LibraryResolver 会在规则求值后按坐标取最后一个版本。
        For Each entry In entries.AsEnumerable().Reverse()
            Dim libraries As JsonElement
            If entry.Root.ValueKind <> JsonValueKind.Object OrElse
               Not entry.Root.TryGetProperty("libraries", libraries) OrElse
               libraries.ValueKind <> JsonValueKind.Array Then Continue For
            For Each libraryElement In libraries.EnumerateArray()
                Dim library = ReadLibrary(libraryElement)
                If library IsNot Nothing AndAlso library.ClientRequired Then result.Libraries.Add(library)
            Next
        Next

        For Each entry In entries.AsEnumerable().Reverse()
            Dim argumentsElement As JsonElement
            If entry.Root.ValueKind = JsonValueKind.Object AndAlso entry.Root.TryGetProperty("arguments", argumentsElement) Then
                result.JvmArguments.AddRange(ReadArgumentList(argumentsElement, "jvm"))
                result.GameArguments.AddRange(ReadArgumentList(argumentsElement, "game"))
            End If
        Next

        Return result
    End Function

    Private Shared Function ReadAssetIndex(element As JsonElement) As AssetIndexInfo
        If element.ValueKind <> JsonValueKind.Object Then Return Nothing
        Return New AssetIndexInfo With {
            .Id = GetString(element, "id"),
            .Url = GetString(element, "url"),
            .Sha1 = GetString(element, "sha1"),
            .Size = GetLong(element, "size"),
            .RelativePath = ""
        }
    End Function

    Private Shared Function ReadDownload(element As JsonElement) As DownloadInfo
        If element.ValueKind <> JsonValueKind.Object Then Return Nothing
        Return New DownloadInfo With {
            .Url = GetString(element, "url"),
            .Sha1 = GetString(element, "sha1"),
            .Size = GetLong(element, "size"),
            .RelativePath = GetString(element, "path")
        }
    End Function

    Private Shared Function ReadLibrary(element As JsonElement) As LibrarySpec
        If element.ValueKind <> JsonValueKind.Object Then Return Nothing
        Dim name As String = GetString(element, "name")
        If String.IsNullOrWhiteSpace(name) Then Return Nothing

        Dim spec As New LibrarySpec With {.Name = name}
        Dim clientReq As JsonElement
        If element.TryGetProperty("clientreq", clientReq) AndAlso clientReq.ValueKind = JsonValueKind.False Then
            spec.ClientRequired = False
        End If
        Dim rules As JsonElement
        If element.TryGetProperty("rules", rules) Then spec.Rules = ReadRules(rules)

        Dim downloads As JsonElement
        If element.TryGetProperty("downloads", downloads) Then
            Dim artifact As JsonElement
            If downloads.ValueKind = JsonValueKind.Object AndAlso downloads.TryGetProperty("artifact", artifact) Then
                spec.Artifact = ReadDownload(artifact)
            End If
        End If

        Dim natives As JsonElement
        If element.TryGetProperty("natives", natives) AndAlso natives.ValueKind = JsonValueKind.Object Then
            Dim selector As String = GetNativeSelector(natives)
            If Not String.IsNullOrWhiteSpace(selector) Then
                selector = selector.Replace("${arch}", If(Is64BitProcess(), "64", "32"))
                spec.NativeClassifier = selector
                Dim classifiers As JsonElement
                If downloads.ValueKind = JsonValueKind.Object AndAlso downloads.TryGetProperty("classifiers", classifiers) Then
                    Dim nativeDownload As JsonElement
                    If classifiers.TryGetProperty(selector, nativeDownload) Then
                        spec.NativeArtifact = ReadDownload(nativeDownload)
                    End If
                End If
                If spec.NativeArtifact Is Nothing Then
                    Dim nativePath As String = MavenPath(name, selector)
                    spec.NativeArtifact = New DownloadInfo With {
                        .RelativePath = nativePath,
                        .Url = JoinMavenUrl(GetString(element, "url"), nativePath)
                    }
                End If
            End If
        End If

        If spec.Artifact Is Nothing AndAlso spec.NativeArtifact Is Nothing Then
            spec.Artifact = New DownloadInfo With {
                .RelativePath = MavenPath(name),
                .Url = JoinMavenUrl(GetString(element, "url"), MavenPath(name))
            }
        ElseIf spec.Artifact IsNot Nothing Then
            If String.IsNullOrWhiteSpace(spec.Artifact.RelativePath) Then spec.Artifact.RelativePath = MavenPath(name)
            If String.IsNullOrWhiteSpace(spec.Artifact.Url) Then spec.Artifact.Url = JoinMavenUrl(GetString(element, "url"), spec.Artifact.RelativePath)
        End If

        If spec.NativeArtifact IsNot Nothing Then
            If String.IsNullOrWhiteSpace(spec.NativeArtifact.RelativePath) Then
                spec.NativeArtifact.RelativePath = MavenPath(name, spec.NativeClassifier)
            End If
            If String.IsNullOrWhiteSpace(spec.NativeArtifact.Url) Then
                spec.NativeArtifact.Url = JoinMavenUrl(GetString(element, "url"), spec.NativeArtifact.RelativePath)
            End If
        End If

        Dim extract As JsonElement
        If element.TryGetProperty("extract", extract) AndAlso extract.ValueKind = JsonValueKind.Object Then
            Dim excludes As JsonElement
            If extract.TryGetProperty("exclude", excludes) AndAlso excludes.ValueKind = JsonValueKind.Array Then
                For Each excluded In excludes.EnumerateArray()
                    If excluded.ValueKind = JsonValueKind.String Then spec.ExtractExcludes.Add(excluded.GetString())
                Next
            End If
        End If
        If spec.ExtractExcludes.Count = 0 Then spec.ExtractExcludes.Add("META-INF/")

        Return spec
    End Function

    Private Shared Function ReadArgumentList(argumentsElement As JsonElement, propertyName As String) As List(Of ArgumentSpec)
        Dim result As New List(Of ArgumentSpec)()
        If argumentsElement.ValueKind <> JsonValueKind.Object Then Return result
        Dim list As JsonElement
        If Not argumentsElement.TryGetProperty(propertyName, list) OrElse list.ValueKind <> JsonValueKind.Array Then Return result

        For Each entry In list.EnumerateArray()
            If entry.ValueKind = JsonValueKind.String Then
                Dim simple As New ArgumentSpec()
                simple.Values.Add(entry.GetString())
                result.Add(simple)
                Continue For
            End If
            If entry.ValueKind <> JsonValueKind.Object Then Continue For

            Dim spec As New ArgumentSpec()
            Dim rules As JsonElement
            If entry.TryGetProperty("rules", rules) Then spec.Rules = ReadRules(rules)
            Dim value As JsonElement
            If entry.TryGetProperty("value", value) Then
                If value.ValueKind = JsonValueKind.String Then
                    spec.Values.Add(value.GetString())
                ElseIf value.ValueKind = JsonValueKind.Array Then
                    For Each item In value.EnumerateArray()
                        If item.ValueKind = JsonValueKind.String Then spec.Values.Add(item.GetString())
                    Next
                End If
            End If
            result.Add(spec)
        Next
        Return result
    End Function

    Private Shared Function ReadRules(element As JsonElement) As List(Of RuleSpec)
        Dim result As New List(Of RuleSpec)()
        If element.ValueKind = JsonValueKind.Object Then
            Dim parsedRule As RuleSpec = ReadRule(element)
            If parsedRule IsNot Nothing Then result.Add(parsedRule)
            Return result
        End If
        If element.ValueKind <> JsonValueKind.Array Then Return result
        For Each ruleElement In element.EnumerateArray()
            Dim rule As RuleSpec = ReadRule(ruleElement)
            If rule IsNot Nothing Then result.Add(rule)
        Next
        Return result
    End Function

    Private Shared Function ReadRule(ruleElement As JsonElement) As RuleSpec
        If ruleElement.ValueKind <> JsonValueKind.Object Then Return Nothing
        Dim rule As New RuleSpec With {.Action = GetString(ruleElement, "action")}
        Dim osElement As JsonElement
        If ruleElement.TryGetProperty("os", osElement) AndAlso osElement.ValueKind = JsonValueKind.Object Then
            rule.OsName = GetString(osElement, "name")
            rule.OsArch = GetString(osElement, "arch")
            rule.OsVersionPattern = GetString(osElement, "version")
        End If
        Dim features As JsonElement
        If ruleElement.TryGetProperty("features", features) AndAlso features.ValueKind = JsonValueKind.Object Then
            For Each feature In features.EnumerateObject()
                If feature.Value.ValueKind = JsonValueKind.True OrElse feature.Value.ValueKind = JsonValueKind.False Then
                    rule.Features(feature.Name) = feature.Value.GetBoolean()
                End If
            Next
        End If
        Return rule
    End Function

    Private Shared Function GetNativeSelector(natives As JsonElement) As String
        Dim osName As String = LaunchEnvironment.Current.OsName
        Dim value As JsonElement
        If natives.TryGetProperty(osName, value) AndAlso value.ValueKind = JsonValueKind.String Then
            Return value.GetString()
        End If
        Return ""
    End Function

    Private Shared Function Is64BitProcess() As Boolean
        Return Environment.Is64BitOperatingSystem
    End Function

    Private Shared Function IsValidVersionId(value As String) As Boolean
        If String.IsNullOrWhiteSpace(value) OrElse value = "." OrElse value = ".." Then Return False
        If value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse value.Contains("\") OrElse value.Contains("/") Then
            Return False
        End If
        Return True
    End Function

    Private Shared Function MavenPath(name As String, Optional classifier As String = "") As String
        Dim parts = name.Split(":"c)
        If parts.Length < 3 Then Return name.Replace(":", "/") & ".jar"
        Dim group As String = parts(0).Replace("."c, "/"c)
        Dim artifact As String = parts(1)
        Dim version As String = parts(2)
        Dim actualClassifier As String = If(String.IsNullOrWhiteSpace(classifier), If(parts.Length >= 4, parts(3), ""), classifier)
        Dim fileName As String = artifact & "-" & version
        If Not String.IsNullOrWhiteSpace(actualClassifier) Then fileName &= "-" & actualClassifier
        Return group & "/" & artifact & "/" & version & "/" & fileName & ".jar"
    End Function

    Private Shared Function JoinMavenUrl(baseUrl As String, relativePath As String) As String
        If String.IsNullOrWhiteSpace(relativePath) Then Return ""
        Dim root As String = If(String.IsNullOrWhiteSpace(baseUrl), "https://libraries.minecraft.net/", baseUrl)
        Return root.TrimEnd("/"c) & "/" & relativePath.TrimStart("/"c)
    End Function

    Private Shared Function InferJavaMajor(versionId As String) As Integer
        Dim match = Text.RegularExpressions.Regex.Match(versionId, "(\d+)\.(\d+)(?:\.(\d+))?")
        If Not match.Success Then Return 8
        Dim major As Integer = Integer.Parse(match.Groups(1).Value, CultureInfo.InvariantCulture)
        Dim minor As Integer = Integer.Parse(match.Groups(2).Value, CultureInfo.InvariantCulture)
        Dim patch As Integer = 0
        If match.Groups(3).Success Then Integer.TryParse(match.Groups(3).Value, patch)
        If major > 1 Then
            If major >= 26 Then Return 25
            Return 21
        End If
        If minor >= 21 Then Return 21
        If minor = 20 AndAlso patch >= 5 Then Return 21
        If minor >= 17 Then Return 17
        Return 8
    End Function

    Private Shared Function GetString(element As JsonElement, propertyName As String) As String
        Dim value As JsonElement
        If element.ValueKind = JsonValueKind.Object AndAlso element.TryGetProperty(propertyName, value) AndAlso
           value.ValueKind = JsonValueKind.String Then Return value.GetString()
        Return ""
    End Function

    Private Shared Function GetLong(element As JsonElement, propertyName As String) As Long
        Dim value As JsonElement
        If element.ValueKind = JsonValueKind.Object AndAlso element.TryGetProperty(propertyName, value) Then
            If value.ValueKind = JsonValueKind.Number Then
                Dim number As Long
                If value.TryGetInt64(number) Then Return number
            End If
        End If
        Return -1
    End Function

    Private Shared Function TryGetInt(element As JsonElement, propertyName As String, ByRef result As Integer) As Boolean
        Dim value As JsonElement
        If element.ValueKind = JsonValueKind.Object AndAlso element.TryGetProperty(propertyName, value) Then
            If value.ValueKind = JsonValueKind.Number Then Return value.TryGetInt32(result)
        End If
        Return False
    End Function

    Private Class VersionEntry
        Public Property Id As String = ""
        Public Property Directory As String = ""
        Public Property JsonPath As String = ""
        Public Property Root As JsonElement
    End Class
End Class
