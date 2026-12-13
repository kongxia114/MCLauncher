Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Encodings.Web
Imports System.Text.Json
Imports System.Text.Json.Nodes

Public Class VersionRenameResult
    Public Property OldId As String = ""
    Public Property NewId As String = ""
    Public Property UpdatedReferenceFiles As New List(Of String)
End Class

''' <summary>重命名已安装版本，并同步目录、JSON/JAR 文件名及 inheritsFrom/jar 引用。</summary>
Public NotInheritable Class VersionManager
    Private Shared ReadOnly Utf8NoBom As New UTF8Encoding(False)
    Private Shared ReadOnly ReservedNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    }

    Private Sub New()
    End Sub

    Public Shared Function NormalizeNewVersionId(value As String) As String
        Dim name As String = If(value, "").Trim()
        If name.Length = 0 Then Throw New InvalidOperationException("新版本名不能为空。")
        If name = "." OrElse name = ".." Then Throw New InvalidOperationException("新版本名无效。")
        If name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse
           name.Contains("\") OrElse name.Contains("/") Then
            Throw New InvalidOperationException("新版本名包含非法字符。")
        End If
        If name.EndsWith(".") OrElse name.EndsWith(" ") Then Throw New InvalidOperationException("版本名不能以句点或空格结尾。")
        If ReservedNames.Contains(name) Then Throw New InvalidOperationException("该名称为 Windows 保留名称，请换一个。")
        Return name
    End Function

    Public Shared Function RenameVersion(minecraftRoot As String, oldId As String, newName As String) As VersionRenameResult
        If String.IsNullOrWhiteSpace(minecraftRoot) Then Throw New InvalidOperationException("游戏目录为空。")
        Dim newId As String = NormalizeNewVersionId(newName)
        If String.Equals(oldId, newId, StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("新版本名不能与原版本名相同。")
        End If
        ValidateExistingId(oldId)

        Dim versionsRoot As String = Path.Combine(minecraftRoot, "versions")
        Dim oldDir As String = Path.Combine(versionsRoot, oldId)
        Dim newDir As String = Path.Combine(versionsRoot, newId)
        If Not Directory.Exists(oldDir) Then Throw New InvalidOperationException("版本目录不存在：" & oldId)
        If Directory.Exists(newDir) OrElse File.Exists(newDir) Then
            Throw New InvalidOperationException("已存在同名版本目录：" & newId)
        End If

        Dim oldJsonPath As String = Path.Combine(oldDir, oldId & ".json")
        If Not File.Exists(oldJsonPath) Then Throw New InvalidOperationException("版本 JSON 不存在：" & oldJsonPath)
        Dim oldJsonText As String = File.ReadAllText(oldJsonPath)
        Dim oldJsonObject As JsonObject = ParseJsonObject(oldJsonText, oldJsonPath)
        oldJsonObject("id") = JsonValue.Create(newId)
        If String.Equals(GetString(oldJsonObject, "jar"), oldId, StringComparison.OrdinalIgnoreCase) Then
            oldJsonObject("jar") = JsonValue.Create(newId)
        End If
        Dim updatedOldJson As String = oldJsonObject.ToJsonString(JsonWriteOptions)

        ' 提前读取并构造所有引用更新，避免重命名过程中才发现 JSON 损坏。
        Dim referenceUpdates As New List(Of PendingReferenceUpdate)()
        For Each versionDir In Directory.GetDirectories(versionsRoot)
            If String.Equals(Path.GetFullPath(versionDir), Path.GetFullPath(oldDir), StringComparison.OrdinalIgnoreCase) Then
                Continue For
            End If
            Dim otherId As String = Path.GetFileName(versionDir)
            Dim otherJsonPath As String = Path.Combine(versionDir, otherId & ".json")
            If Not File.Exists(otherJsonPath) Then Continue For

            Dim original As String = File.ReadAllText(otherJsonPath)
            Dim root As JsonObject = ParseJsonObject(original, otherJsonPath)
            Dim changed As Boolean = False
            If String.Equals(GetString(root, "inheritsFrom"), oldId, StringComparison.OrdinalIgnoreCase) Then
                root("inheritsFrom") = JsonValue.Create(newId)
                changed = True
            End If
            If String.Equals(GetString(root, "jar"), oldId, StringComparison.OrdinalIgnoreCase) Then
                root("jar") = JsonValue.Create(newId)
                changed = True
            End If
            If changed Then
                referenceUpdates.Add(New PendingReferenceUpdate With {
                    .Path = otherJsonPath,
                    .Original = original,
                    .Updated = root.ToJsonString(JsonWriteOptions),
                    .VersionId = otherId
                })
            End If
        Next

        Dim oldJarPath As String = Path.Combine(oldDir, oldId & ".jar")
        Dim newJarPath As String = Path.Combine(oldDir, newId & ".jar")
        Dim hasJar As Boolean = File.Exists(oldJarPath)
        If File.Exists(Path.Combine(oldDir, newId & ".json")) OrElse (hasJar AndAlso File.Exists(newJarPath)) Then
            Throw New InvalidOperationException("版本目录内已存在目标文件名。")
        End If

        Dim moved As Boolean = False
        Dim jsonRenamed As Boolean = False
        Dim jarRenamed As Boolean = False
        Try
            Directory.Move(oldDir, newDir)
            moved = True

            Dim newJsonPath As String = Path.Combine(newDir, newId & ".json")
            File.Move(Path.Combine(newDir, oldId & ".json"), newJsonPath)
            jsonRenamed = True

            Dim newJarInside As String = Path.Combine(newDir, newId & ".jar")
            If hasJar Then
                File.Move(Path.Combine(newDir, oldId & ".jar"), newJarInside)
                jarRenamed = True
            End If

            File.WriteAllText(newJsonPath, updatedOldJson, Utf8NoBom)
            For Each update In referenceUpdates
                File.WriteAllText(update.Path, update.Updated, Utf8NoBom)
            Next

            Return New VersionRenameResult With {
                .OldId = oldId,
                .NewId = newId,
                .UpdatedReferenceFiles = referenceUpdates.Select(Function(item) item.VersionId).ToList()
            }
        Catch ex As Exception
            ' 尽量恢复原状。先恢复其他版本引用，再把版本目录/文件名还原。
            For Each update In referenceUpdates
                Try
                    File.WriteAllText(update.Path, update.Original, Utf8NoBom)
                Catch
                End Try
            Next
            Try
                If moved Then
                    Dim currentJson As String = Path.Combine(newDir, newId & ".json")
                    If File.Exists(currentJson) Then
                        Try
                            File.WriteAllText(currentJson, oldJsonText, Utf8NoBom)
                        Catch
                        End Try
                        If jsonRenamed AndAlso Not File.Exists(Path.Combine(newDir, oldId & ".json")) Then
                            File.Move(currentJson, Path.Combine(newDir, oldId & ".json"))
                        End If
                    Else
                        Dim oldJsonInside As String = Path.Combine(newDir, oldId & ".json")
                        If File.Exists(oldJsonInside) Then File.WriteAllText(oldJsonInside, oldJsonText, Utf8NoBom)
                    End If

                    If hasJar AndAlso jarRenamed Then
                        Dim newJarInside As String = Path.Combine(newDir, newId & ".jar")
                        Dim oldJarInside As String = Path.Combine(newDir, oldId & ".jar")
                        If File.Exists(newJarInside) AndAlso Not File.Exists(oldJarInside) Then
                            File.Move(newJarInside, oldJarInside)
                        End If
                    End If
                    If Directory.Exists(newDir) AndAlso Not Directory.Exists(oldDir) Then Directory.Move(newDir, oldDir)
                End If
            Catch rollbackError As Exception
                Throw New InvalidOperationException("重命名失败，且回滚不完整：" & ex.Message & " / " & rollbackError.Message, ex)
            End Try
            Throw New InvalidOperationException("重命名失败，已尝试恢复原状：" & ex.Message, ex)
        End Try
    End Function

    Private Shared ReadOnly Property JsonWriteOptions As JsonSerializerOptions
        Get
            Return New JsonSerializerOptions With {
                .WriteIndented = True,
                .Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }
        End Get
    End Property

    Private Shared Function ParseJsonObject(text As String, path As String) As JsonObject
        Try
            Dim options As New JsonDocumentOptions With {
                .CommentHandling = JsonCommentHandling.Skip,
                .AllowTrailingCommas = True
            }
            Dim node As JsonNode = JsonNode.Parse(text, New JsonNodeOptions(), options)
            Dim obj = TryCast(node, JsonObject)
            If obj Is Nothing Then Throw New InvalidOperationException("JSON 根节点不是对象。")
            Return obj
        Catch ex As Exception
            Throw New InvalidOperationException("无法解析版本 JSON：" & path & "；" & ex.Message, ex)
        End Try
    End Function

    Private Shared Function GetString(obj As JsonObject, propertyName As String) As String
        Dim node As JsonNode = Nothing
        If obj.TryGetPropertyValue(propertyName, node) AndAlso node IsNot Nothing AndAlso
           node.GetValueKind() = JsonValueKind.String Then
            Return node.GetValue(Of String)()
        End If
        Return ""
    End Function

    Private Shared Sub ValidateExistingId(id As String)
        If String.IsNullOrWhiteSpace(id) OrElse id = "." OrElse id = ".." Then
            Throw New InvalidOperationException("原版本名无效。")
        End If
        If id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse id.Contains("\") OrElse id.Contains("/") Then
            Throw New InvalidOperationException("原版本名无效。")
        End If
    End Sub

    Private Class PendingReferenceUpdate
        Public Property Path As String = ""
        Public Property Original As String = ""
        Public Property Updated As String = ""
        Public Property VersionId As String = ""
    End Class
End Class
