Imports System.Collections.Generic
Imports System.Net
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Serialization

''' <summary>LittleSkin Yggdrasil 账号。AccessToken 只在本机以 DPAPI 加密保存。</summary>
Public Class LittleSkinAccount
    Public Property ApiRoot As String = LittleSkinAuthService.DefaultApiRoot
    Public Property AccessToken As String = ""
    Public Property ClientToken As String = ""
    Public Property Uuid As String = ""
    Public Property Name As String = ""
    Public Property SkinUrl As String = ""
    Public Property SkinModel As String = ""

    <JsonIgnore>
    Public ReadOnly Property IsValid As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(AccessToken) AndAlso
                   Not String.IsNullOrWhiteSpace(Uuid) AndAlso
                   Not String.IsNullOrWhiteSpace(Name)
        End Get
    End Property
End Class

Friend Class LittleSkinException
    Inherits Exception

    Public ReadOnly Property StatusCode As HttpStatusCode?

    Public Sub New(message As String)
        MyBase.New(message)
    End Sub

    Public Sub New(message As String, status As HttpStatusCode)
        MyBase.New(message)
        StatusCode = status
    End Sub
End Class

''' <summary>LittleSkin 传统 Yggdrasil 登录、令牌校验与角色材质查询。</summary>
Public Class LittleSkinAuthService
    Public Const DefaultApiRoot As String = "https://littleskin.cn/api/yggdrasil"

    Private Shared ReadOnly Http As HttpClient = CreateHttpClient()

    Private Shared Function CreateHttpClient() As HttpClient
        Dim client As New HttpClient()
        client.Timeout = TimeSpan.FromSeconds(30)
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MCLauncher/5.31")
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json")
        Return client
    End Function

    Public Async Function AuthenticateAsync(accountName As String, password As String,
                                            Optional apiRoot As String = DefaultApiRoot) As Task(Of LittleSkinAccount)
        If String.IsNullOrWhiteSpace(accountName) Then Throw New LittleSkinException("请输入 LittleSkin 账号或邮箱。")
        If String.IsNullOrWhiteSpace(password) Then Throw New LittleSkinException("请输入 LittleSkin 密码。")

        Dim clientToken As String = Guid.NewGuid().ToString("N")
        Dim payload = New With {
            .agent = New With {.name = "Minecraft", .version = 1},
            .username = accountName.Trim(),
            .password = password,
            .clientToken = clientToken,
            .requestUser = True
        }

        Dim root As String = If(String.IsNullOrWhiteSpace(apiRoot), DefaultApiRoot, apiRoot).TrimEnd("/"c)
        Dim account As LittleSkinAccount
        Dim bindingProfile As ProfileInfo = Nothing
        Dim needsBinding As Boolean

        Dim document = Await PostJsonAsync(root, "/authserver/authenticate", payload).ConfigureAwait(False)
        Using document
            Dim accessToken As String = GetText(document.RootElement, "accessToken")
            If String.IsNullOrWhiteSpace(accessToken) Then Throw New LittleSkinException("登录失败：服务器未返回访问令牌。")

            Dim profiles = ReadProfiles(document.RootElement)
            Dim selected = ReadProfile(document.RootElement, "selectedProfile")
            If selected Is Nothing Then
                If profiles.Count = 0 Then
                    Throw New LittleSkinException("该 LittleSkin 账号下没有角色，请先在皮肤站创建角色。")
                End If
                selected = profiles(0)
                needsBinding = True
                bindingProfile = selected
            End If
            account = MapAccount(root, document.RootElement, clientToken, selected)
        End Using

        If needsBinding Then
            Dim refreshed = Await RefreshCoreAsync(root, account.AccessToken, account.ClientToken, bindingProfile).ConfigureAwait(False)
            Using refreshed
                account = MapAccount(root, refreshed.RootElement, account.ClientToken, bindingProfile)
            End Using
        End If

        Await RefreshSkinAsync(account).ConfigureAwait(False)
        Return account
    End Function

    Public Async Function ValidateAsync(account As LittleSkinAccount) As Task(Of Boolean)
        If account Is Nothing OrElse String.IsNullOrWhiteSpace(account.AccessToken) Then Return False
        Dim apiRoot As String = If(String.IsNullOrWhiteSpace(account.ApiRoot), DefaultApiRoot, account.ApiRoot)
        Dim payload = New With {
            .accessToken = account.AccessToken,
            .clientToken = account.ClientToken
        }
        Try
            Using content As New StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                Using response = Await Http.PostAsync(apiRoot.TrimEnd("/"c) & "/authserver/validate", content).ConfigureAwait(False)
                    If response.StatusCode = HttpStatusCode.NoContent Then Return True
                    If response.StatusCode = HttpStatusCode.Unauthorized OrElse
                       response.StatusCode = HttpStatusCode.Forbidden Then Return False
                    Throw New LittleSkinException("LittleSkin 登录状态校验失败（HTTP " & CInt(response.StatusCode) & "）。",
                                                  response.StatusCode)
                End Using
            End Using
        Catch ex As LittleSkinException
            Throw
        Catch ex As TaskCanceledException
            Throw New LittleSkinException("校验 LittleSkin 登录状态超时，请检查网络后重试。")
        Catch ex As HttpRequestException
            Throw New LittleSkinException("无法连接 LittleSkin 校验登录状态：" & ex.Message)
        End Try
    End Function

    Public Async Function RefreshAsync(account As LittleSkinAccount) As Task(Of LittleSkinAccount)
        If account Is Nothing Then Throw New LittleSkinException("尚未登录 LittleSkin。")
        Dim apiRoot As String = If(String.IsNullOrWhiteSpace(account.ApiRoot), DefaultApiRoot, account.ApiRoot)
        Dim fallback As New ProfileInfo With {.Id = account.Uuid, .Name = account.Name}
        Dim refreshed = Await RefreshCoreAsync(apiRoot, account.AccessToken, account.ClientToken, Nothing).ConfigureAwait(False)
        Dim updated As LittleSkinAccount
        Using refreshed
            updated = MapAccount(apiRoot, refreshed.RootElement, account.ClientToken, fallback)
        End Using
        Await RefreshSkinAsync(updated).ConfigureAwait(False)
        Return updated
    End Function

    Private Async Function RefreshCoreAsync(apiRoot As String, accessToken As String, clientToken As String,
                                            profile As ProfileInfo) As Task(Of JsonDocument)
        Dim payload As Object
        If profile IsNot Nothing Then
            payload = New With {
                .accessToken = accessToken,
                .clientToken = clientToken,
                .selectedProfile = New With {.id = profile.Id, .name = profile.Name},
                .requestUser = True
            }
        Else
            payload = New With {
                .accessToken = accessToken,
                .clientToken = clientToken,
                .requestUser = True
            }
        End If
        Return Await PostJsonAsync(apiRoot, "/authserver/refresh", payload).ConfigureAwait(False)
    End Function

    ''' <summary>
    ''' 读取角色当前材质。使用 authlib-injector 启动后，游戏会自动加载这里的皮肤；
    ''' LittleSkin 不提供可用于上传皮肤的 Yggdrasil 端点。
    ''' </summary>
    Public Async Function RefreshSkinAsync(account As LittleSkinAccount) As Task
        If account Is Nothing OrElse String.IsNullOrWhiteSpace(account.Uuid) Then Return
        Dim apiRoot As String = If(String.IsNullOrWhiteSpace(account.ApiRoot), DefaultApiRoot, account.ApiRoot)
        Dim url As String = apiRoot.TrimEnd("/"c) & "/sessionserver/session/minecraft/profile/" & account.Uuid
        Try
            Using response = Await Http.GetAsync(url).ConfigureAwait(False)
                If Not response.IsSuccessStatusCode Then Return
                Dim body As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                If String.IsNullOrWhiteSpace(body) Then Return
                Using document = JsonDocument.Parse(body)
                    Dim properties As JsonElement
                    If Not document.RootElement.TryGetProperty("properties", properties) OrElse
                       properties.ValueKind <> JsonValueKind.Array Then Return
                    For Each item In properties.EnumerateArray()
                        If GetText(item, "name") <> "textures" Then Continue For
                        Dim encoded As String = GetText(item, "value")
                        If String.IsNullOrWhiteSpace(encoded) Then Continue For
                        Dim decoded As Byte() = Convert.FromBase64String(encoded)
                        Using textureDocument = JsonDocument.Parse(decoded)
                            Dim textures As JsonElement
                            If Not textureDocument.RootElement.TryGetProperty("textures", textures) Then Return
                            Dim skin As JsonElement
                            If textures.TryGetProperty("SKIN", skin) Then
                                account.SkinUrl = GetText(skin, "url")
                                Dim metadata As JsonElement
                                If skin.TryGetProperty("metadata", metadata) Then
                                    account.SkinModel = GetText(metadata, "model")
                                End If
                            End If
                            Return
                        End Using
                    Next
                End Using
            End Using
        Catch
            ' 材质查询失败不应阻止登录或启动；authlib-injector 仍会在游戏内尝试加载。
        End Try
    End Function

    Private Shared Async Function PostJsonAsync(apiRoot As String, path As String, payload As Object) As Task(Of JsonDocument)
        Dim url As String = apiRoot.TrimEnd("/"c) & path
        Try
            Dim json As String = JsonSerializer.Serialize(payload)
            Using content As New StringContent(json, Encoding.UTF8, "application/json")
                Using response = Await Http.PostAsync(url, content).ConfigureAwait(False)
                    Dim body As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                    If Not response.IsSuccessStatusCode Then
                        Throw New LittleSkinException(ReadErrorMessage(body, response.StatusCode), response.StatusCode)
                    End If
                    If String.IsNullOrWhiteSpace(body) Then
                        Throw New LittleSkinException("LittleSkin 返回了空响应。")
                    End If
                    Return JsonDocument.Parse(body)
                End Using
            End Using
        Catch ex As LittleSkinException
            Throw
        Catch ex As TaskCanceledException
            Throw New LittleSkinException("连接 LittleSkin 超时，请检查网络后重试。")
        Catch ex As HttpRequestException
            Throw New LittleSkinException("无法连接 LittleSkin：" & ex.Message)
        End Try
    End Function

    Private Shared Function ReadErrorMessage(body As String, status As HttpStatusCode) As String
        Try
            If Not String.IsNullOrWhiteSpace(body) Then
                Using document = JsonDocument.Parse(body)
                    Dim message As String = GetText(document.RootElement, "errorMessage")
                    If String.IsNullOrWhiteSpace(message) Then
                        message = GetText(document.RootElement, "message")
                    End If
                    If Not String.IsNullOrWhiteSpace(message) Then
                        Return "LittleSkin 登录失败：" & message
                    End If
                End Using
            End If
        Catch
        End Try
        Return "LittleSkin 登录失败（HTTP " & CInt(status) & "）。"
    End Function

    Private Shared Function MapAccount(apiRoot As String, root As JsonElement, fallbackClientToken As String,
                                       Optional fallbackProfile As ProfileInfo = Nothing) As LittleSkinAccount
        Dim accessToken As String = GetText(root, "accessToken")
        Dim profile = ReadProfile(root, "selectedProfile")
        If profile Is Nothing Then
            Dim profiles = ReadProfiles(root)
            If profiles.Count > 0 Then profile = profiles(0)
        End If
        If profile Is Nothing Then profile = fallbackProfile
        If profile Is Nothing OrElse String.IsNullOrWhiteSpace(accessToken) Then
            Throw New LittleSkinException("该 LittleSkin 账号下没有可用角色。")
        End If

        Dim token As String = GetText(root, "clientToken")
        If String.IsNullOrWhiteSpace(token) Then token = fallbackClientToken
        Return New LittleSkinAccount With {
            .ApiRoot = apiRoot.TrimEnd("/"c),
            .AccessToken = accessToken,
            .ClientToken = token,
            .Uuid = profile.Id,
            .Name = profile.Name
        }
    End Function

    Private Shared Function ReadProfile(root As JsonElement, propertyName As String) As ProfileInfo
        Dim profile As JsonElement
        If Not root.TryGetProperty(propertyName, profile) OrElse profile.ValueKind <> JsonValueKind.Object Then Return Nothing
        Dim id As String = GetText(profile, "id")
        Dim name As String = GetText(profile, "name")
        If String.IsNullOrWhiteSpace(id) OrElse String.IsNullOrWhiteSpace(name) Then Return Nothing
        Return New ProfileInfo With {.Id = id, .Name = name}
    End Function

    Private Shared Function ReadProfiles(root As JsonElement) As List(Of ProfileInfo)
        Dim result As New List(Of ProfileInfo)()
        Dim profiles As JsonElement
        If Not root.TryGetProperty("availableProfiles", profiles) OrElse profiles.ValueKind <> JsonValueKind.Array Then Return result
        For Each profile In profiles.EnumerateArray()
            Dim id As String = GetText(profile, "id")
            Dim name As String = GetText(profile, "name")
            If Not String.IsNullOrWhiteSpace(id) AndAlso Not String.IsNullOrWhiteSpace(name) Then
                result.Add(New ProfileInfo With {.Id = id, .Name = name})
            End If
        Next
        Return result
    End Function

    Private Shared Function GetText(element As JsonElement, propertyName As String) As String
        Dim value As JsonElement
        If element.ValueKind = JsonValueKind.Object AndAlso element.TryGetProperty(propertyName, value) AndAlso
           value.ValueKind = JsonValueKind.String Then
            Return value.GetString()
        End If
        Return ""
    End Function

    Private Class ProfileInfo
        Public Property Id As String = ""
        Public Property Name As String = ""
    End Class
End Class

''' <summary>使用 Windows DPAPI(CurrentUser) 保存 LittleSkin 令牌，不保存账号密码。</summary>
Friend NotInheritable Class AccountStore
    Private Shared ReadOnly Entropy As Byte() = Encoding.UTF8.GetBytes("MCLauncher.LittleSkin.v1")
    Private Shared ReadOnly StorePath As String =
        IO.Path.Combine(LauncherPaths.DataDirectory, "account.dat")

    Private Sub New()
    End Sub

    Public Shared Function Load() As LittleSkinAccount
        Try
            If Not IO.File.Exists(StorePath) Then Return Nothing
            Dim clear = ProtectedData.Unprotect(IO.File.ReadAllBytes(StorePath), Entropy, DataProtectionScope.CurrentUser)
            Return JsonSerializer.Deserialize(Of LittleSkinAccount)(Encoding.UTF8.GetString(clear))
        Catch
            Return Nothing
        End Try
    End Function

    Public Shared Function Save(account As LittleSkinAccount) As Boolean
        If account Is Nothing Then Return False
        Try
            IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(StorePath))
            Dim json As String = JsonSerializer.Serialize(account)
            Dim encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), Entropy, DataProtectionScope.CurrentUser)
            IO.File.WriteAllBytes(StorePath, encrypted)
            Return True
        Catch
            ' 加密存储不可用时仍允许本次登录，但不写明文凭据。
            Return False
        End Try
    End Function

    Public Shared Sub Clear()
        Try
            If IO.File.Exists(StorePath) Then IO.File.Delete(StorePath)
        Catch
        End Try
    End Sub
End Class
