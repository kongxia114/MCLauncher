Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

Public Class ModrinthProject
    Public Property Id As String = ""
    Public Property Slug As String = ""
    Public Property Author As String = ""
    Public Property Title As String = ""
    Public Property Description As String = ""
    Public Property LatestVersionId As String = ""
End Class

Public Class ModrinthVersion
    Public Property Id As String = ""
    Public Property Name As String = ""
    Public Property VersionNumber As String = ""
    Public Property GameVersions As New List(Of String)()
    Public Property Loaders As New List(Of String)()
    Public Property DatePublished As DateTime
    Public Property VersionType As String = ""
    Public Property PrimaryFile As ModrinthFile
End Class

Public Class ModrinthFile
    Public Property Url As String = ""
    Public Property FileName As String = ""
End Class

''' <summary>Modrinth v2 搜索、版本文件解析和下载。</summary>
Public NotInheritable Class ModrinthService
    Private Const ApiRoot As String = "https://api.modrinth.com/v2"
    Private Shared ReadOnly Http As HttpClient = CreateHttpClient()

    Private Sub New()
    End Sub

    Public Shared Async Function SearchAsync(projectType As String, query As String) As Task(Of List(Of ModrinthProject))
        Dim facets As String = "[[""project_type:" & projectType & """]]"
        Dim index As String = If(String.IsNullOrWhiteSpace(query), "downloads", "relevance")
        Dim url As String = ApiRoot & "/search?limit=30&index=" & index &
                            "&query=" & Uri.EscapeDataString(If(query, "")) &
                            "&facets=" & Uri.EscapeDataString(facets)
        Dim json As String = Await Http.GetStringAsync(url).ConfigureAwait(False)
        Dim result As New List(Of ModrinthProject)()
        Using document = JsonDocument.Parse(json)
            Dim hits As JsonElement
            If Not document.RootElement.TryGetProperty("hits", hits) Then Return result
            For Each hit In hits.EnumerateArray()
                result.Add(New ModrinthProject With {
                    .Id = GetString(hit, "project_id"),
                    .Slug = GetString(hit, "slug"),
                    .Author = GetString(hit, "author"),
                    .Title = GetString(hit, "title"),
                    .Description = GetString(hit, "description"),
                    .LatestVersionId = GetString(hit, "latest_version")
                })
            Next
        End Using
        Return result
    End Function

    Public Shared Async Function GetVersionsAsync(project As ModrinthProject) As Task(Of List(Of ModrinthVersion))
        Dim result As New List(Of ModrinthVersion)()
        If project Is Nothing Then Return result
        Dim projectId As String = If(String.IsNullOrWhiteSpace(project.Id), project.Slug, project.Id)
        If String.IsNullOrWhiteSpace(projectId) Then Return result
        Dim json As String = Await Http.GetStringAsync(ApiRoot & "/project/" & Uri.EscapeDataString(projectId) & "/version").ConfigureAwait(False)
        Return ParseVersions(json)
    End Function

    ''' <summary>获取指定游戏版本/加载器下最新的稳定项目文件，用于自动补装 Fabric API。</summary>
    Public Shared Async Function GetCompatibleVersionAsync(projectSlug As String, gameVersion As String,
                                                           loaderKey As String) As Task(Of ModrinthVersion)
        If String.IsNullOrWhiteSpace(projectSlug) OrElse String.IsNullOrWhiteSpace(gameVersion) Then Return Nothing
        Dim gameFacet As String = "[""" & gameVersion & """]"
        Dim loaderFacet As String = "[""" & loaderKey & """]"
        Dim url As String = ApiRoot & "/project/" & Uri.EscapeDataString(projectSlug) & "/version" &
                            "?game_versions=" & Uri.EscapeDataString(gameFacet) &
                            "&loaders=" & Uri.EscapeDataString(loaderFacet)
        Dim json As String = Await Http.GetStringAsync(url).ConfigureAwait(False)
        Dim versions = ParseVersions(json)
        Dim preferred = versions.FirstOrDefault(Function(item) item.PrimaryFile IsNot Nothing AndAlso
                                                           String.Equals(item.VersionType, "release", StringComparison.OrdinalIgnoreCase))
        If preferred IsNot Nothing Then Return preferred
        Return versions.FirstOrDefault(Function(item) item.PrimaryFile IsNot Nothing)
    End Function

    Private Shared Function ParseVersions(json As String) As List(Of ModrinthVersion)
        Dim result As New List(Of ModrinthVersion)()
        Using document = JsonDocument.Parse(json)
            If document.RootElement.ValueKind <> JsonValueKind.Array Then Return result
            For Each item In document.RootElement.EnumerateArray()
                Dim published As DateTime
                DateTime.TryParse(GetString(item, "date_published"), CultureInfo.InvariantCulture,
                                  DateTimeStyles.RoundtripKind, published)
                result.Add(New ModrinthVersion With {
                    .Id = GetString(item, "id"),
                    .Name = GetString(item, "name"),
                    .VersionNumber = GetString(item, "version_number"),
                    .GameVersions = ReadStringList(item, "game_versions"),
                    .Loaders = ReadStringList(item, "loaders"),
                    .DatePublished = published,
                    .VersionType = GetString(item, "version_type"),
                    .PrimaryFile = ReadFileFromVersionElement(item)
                })
            Next
        End Using
        Return result.OrderByDescending(Function(item) item.DatePublished).ToList()
    End Function

    Private Shared Function ReadStringList(element As JsonElement, propertyName As String) As List(Of String)
        Dim result As New List(Of String)()
        Dim value As JsonElement
        If element.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.Array Then
            For Each item In value.EnumerateArray()
                If item.ValueKind = JsonValueKind.String Then result.Add(item.GetString())
            Next
        End If
        Return result
    End Function

    Public Shared Async Function GetPrimaryFileAsync(project As ModrinthProject) As Task(Of ModrinthFile)
        If project Is Nothing Then Return Nothing
        Dim versionJson As String = ""
        If Not String.IsNullOrWhiteSpace(project.LatestVersionId) Then
            versionJson = Await Http.GetStringAsync(ApiRoot & "/version/" & Uri.EscapeDataString(project.LatestVersionId)).ConfigureAwait(False)
            Dim file = ReadFileFromVersion(versionJson)
            If file IsNot Nothing Then Return file
        End If

        Dim projectId As String = If(String.IsNullOrWhiteSpace(project.Id), project.Slug, project.Id)
        If String.IsNullOrWhiteSpace(projectId) Then Return Nothing
        Dim versionsJson As String = Await Http.GetStringAsync(ApiRoot & "/project/" & Uri.EscapeDataString(projectId) & "/version").ConfigureAwait(False)
        Using document = JsonDocument.Parse(versionsJson)
            If document.RootElement.ValueKind <> JsonValueKind.Array Then Return Nothing
            For Each version In document.RootElement.EnumerateArray()
                Dim file = ReadFileFromVersionElement(version)
                If file IsNot Nothing Then Return file
            Next
        End Using
        Return Nothing
    End Function

    Public Shared Async Function DownloadFileAsync(url As String, folder As String, fileName As String,
                                                  progress As IProgress(Of Integer),
                                                  cancellationToken As CancellationToken) As Task(Of String)
        Directory.CreateDirectory(folder)
        Dim safeName As String = Path.GetFileName(fileName)
        If String.IsNullOrWhiteSpace(safeName) Then Throw New InvalidOperationException("下载文件名无效。")
        Dim destination As String = Path.Combine(folder, safeName)
        Using response As HttpResponseMessage = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(False)
            response.EnsureSuccessStatusCode()
            Dim total As Long = response.Content.Headers.ContentLength.GetValueOrDefault()
            Using input As Stream = Await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(False)
                Using output As New FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                    Dim buffer(81919) As Byte
                    Dim received As Long = 0
                    Dim lastPercent As Integer = -1
                    While True
                        Dim read As Integer = Await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(False)
                        If read = 0 Then Exit While
                        Await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(False)
                        received += read
                        If total > 0 Then
                            Dim percent As Integer = CInt(Math.Min(100, received * 100 \ total))
                            If percent <> lastPercent Then
                                lastPercent = percent
                                progress?.Report(percent)
                            End If
                        End If
                    End While
                End Using
            End Using
        End Using
        progress?.Report(100)
        Return destination
    End Function

    Private Shared Function ReadFileFromVersion(json As String) As ModrinthFile
        Using document = JsonDocument.Parse(json)
            Return ReadFileFromVersionElement(document.RootElement)
        End Using
    End Function

    Private Shared Function ReadFileFromVersionElement(version As JsonElement) As ModrinthFile
        Dim files As JsonElement
        If Not version.TryGetProperty("files", files) OrElse files.ValueKind <> JsonValueKind.Array Then Return Nothing
        Dim fallback As ModrinthFile = Nothing
        For Each file In files.EnumerateArray()
            Dim url As String = GetString(file, "url")
            Dim fileName As String = GetString(file, "filename")
            If String.IsNullOrWhiteSpace(url) OrElse String.IsNullOrWhiteSpace(fileName) Then Continue For
            Dim candidate As New ModrinthFile With {.Url = url, .FileName = fileName}
            If fallback Is Nothing Then fallback = candidate
            Dim primary As JsonElement
            If file.TryGetProperty("primary", primary) AndAlso primary.ValueKind = JsonValueKind.True Then Return candidate
        Next
        Return fallback
    End Function

    Private Shared Function GetString(element As JsonElement, propertyName As String) As String
        Dim value As JsonElement
        If element.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.String Then
            Return value.GetString()
        End If
        Return ""
    End Function

    Private Shared Function CreateHttpClient() As HttpClient
        Dim handler As New HttpClientHandler()
        Dim proxyValue As String = Environment.GetEnvironmentVariable("HTTPS_PROXY")
        If String.IsNullOrWhiteSpace(proxyValue) Then proxyValue = Environment.GetEnvironmentVariable("HTTP_PROXY")
        If Not String.IsNullOrWhiteSpace(proxyValue) Then
            Try
                handler.Proxy = New WebProxy(proxyValue)
                handler.UseProxy = True
            Catch
            End Try
        End If
        Dim client As New HttpClient(handler) With {.Timeout = TimeSpan.FromSeconds(30)}
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MCLauncher/5.1.3 (https://github.com/kongxia114/MCLauncher)")
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json")
        Return client
    End Function
End Class
