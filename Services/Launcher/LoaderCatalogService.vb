Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Text.Json
Imports System.Threading.Tasks

Public Class LoaderVersionInfo
    Public Property Version As String = ""
    Public Property Stable As Boolean = True
    Public Property Type As String = ""
    Public Property Patch As String = ""
End Class

Public Class LoaderCatalogInfo
    Public Property Key As String = ""
    Public Property Name As String = ""
    Public Property Versions As New List(Of LoaderVersionInfo)()
    Public Property ErrorMessage As String = ""

    Public ReadOnly Property Latest As LoaderVersionInfo
        Get
            Return Versions.FirstOrDefault()
        End Get
    End Property
End Class

''' <summary>通过 BMCLAPI / Fabric / Quilt 接口获取各加载器版本目录。</summary>
Public NotInheritable Class LoaderCatalogService
    Private Const Bmclapi As String = "https://bmclapi2.bangbang93.com"
    Private Const QuiltMeta As String = "https://meta.quiltmc.org"
    Private Shared ReadOnly Http As HttpClient = CreateHttpClient()

    Private Sub New()
    End Sub

    Public Shared Async Function LoadAllAsync(mcVersion As String) As Task(Of List(Of LoaderCatalogInfo))
        Dim definitions = {
            ("forge", "Forge", Bmclapi & "/forge/minecraft/" & Uri.EscapeDataString(mcVersion)),
            ("neoforge", "NeoForge", Bmclapi & "/neoforge/list/" & Uri.EscapeDataString(mcVersion)),
            ("fabric", "Fabric", Bmclapi & "/fabric-meta/v2/versions/loader/" & Uri.EscapeDataString(mcVersion)),
            ("quilt", "Quilt", QuiltMeta & "/v3/versions/loader/" & Uri.EscapeDataString(mcVersion)),
            ("optifine", "OptiFine", Bmclapi & "/optifine/" & Uri.EscapeDataString(mcVersion))
        }
        Dim tasks = definitions.Select(Function(item) LoadOneAsync(item.Item1, item.Item2, item.Item3)).ToArray()
        Dim results = Await Task.WhenAll(tasks).ConfigureAwait(False)
        Return results.ToList()
    End Function

    Private Shared Async Function LoadOneAsync(key As String, name As String, url As String) As Task(Of LoaderCatalogInfo)
        Dim result As New LoaderCatalogInfo With {.Key = key, .Name = name}
        Try
            Dim json As String = Await Http.GetStringAsync(url).ConfigureAwait(False)
            Using document = JsonDocument.Parse(json)
                If document.RootElement.ValueKind <> JsonValueKind.Array Then
                    result.ErrorMessage = "接口返回格式不正确"
                    Return result
                End If
                For Each item In document.RootElement.EnumerateArray()
                    Dim version As New LoaderVersionInfo()
                    Select Case key
                        Case "fabric", "quilt"
                            Dim loader As JsonElement
                            If item.TryGetProperty("loader", loader) Then
                                version.Version = GetString(loader, "version")
                                version.Stable = GetBool(loader, "stable")
                            End If
                        Case "forge", "neoforge"
                            version.Version = GetString(item, "version")
                            version.Stable = True
                        Case "optifine"
                            version.Patch = GetString(item, "patch")
                            version.Type = GetString(item, "type")
                            Dim fileName As String = GetString(item, "filename")
                            If version.Type.ToLowerInvariant().Contains("preview") OrElse
                               fileName.StartsWith("preview_", StringComparison.OrdinalIgnoreCase) Then
                                Continue For
                            End If
                            version.Version = If(String.IsNullOrWhiteSpace(version.Patch),
                                                 IO.Path.GetFileNameWithoutExtension(fileName),
                                                 version.Patch)
                            version.Stable = True
                    End Select
                    If Not String.IsNullOrWhiteSpace(version.Version) Then result.Versions.Add(version)
                Next
            End Using
            result.Versions = result.Versions.
                OrderByDescending(Function(item) item.Version, New NaturalVersionComparer()).
                ToList()
        Catch ex As Exception
            result.ErrorMessage = ex.Message
        End Try
        Return result
    End Function

    Private Shared Function GetString(element As JsonElement, propertyName As String) As String
        Dim value As JsonElement
        If element.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.String Then
            Return value.GetString()
        End If
        Return ""
    End Function

    Private Shared Function GetBool(element As JsonElement, propertyName As String) As Boolean
        Dim value As JsonElement
        If element.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.True Then Return True
        If element.TryGetProperty(propertyName, value) AndAlso value.ValueKind = JsonValueKind.False Then Return False
        Return False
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
        Return client
    End Function

    Private Class NaturalVersionComparer
        Implements IComparer(Of String)

        Public Function Compare(x As String, y As String) As Integer Implements IComparer(Of String).Compare
            Dim left = Parse(x)
            Dim right = Parse(y)
            For index As Integer = 0 To Math.Max(left.Count, right.Count) - 1
                Dim l As Integer = If(index < left.Count, left(index), 0)
                Dim r As Integer = If(index < right.Count, right(index), 0)
                If l <> r Then Return l.CompareTo(r)
            Next
            Return String.Compare(x, y, StringComparison.OrdinalIgnoreCase)
        End Function

        Private Shared Function Parse(value As String) As List(Of Integer)
            Dim result As New List(Of Integer)()
            For Each part In If(value, "").Split({"."c, "-"c, "_"c, "+"c}, StringSplitOptions.RemoveEmptyEntries)
                Dim number As Integer
                If Integer.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, number) Then
                    result.Add(number)
                Else
                    Dim digits As String = New String(part.Where(AddressOf Char.IsDigit).ToArray())
                    If Integer.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, number) Then result.Add(number)
                End If
            Next
            Return result
        End Function
    End Class
End Class
