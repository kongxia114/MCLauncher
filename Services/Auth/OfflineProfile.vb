Imports System.Security.Cryptography
Imports System.Text

''' <summary>标准离线玩家档案：OfflinePlayer:name + MD5，Java nameUUIDFromBytes 等价实现。</summary>
Public NotInheritable Class OfflineProfile
    Private Sub New()
    End Sub

    Public Shared Function Create(playerName As String) As LittleSkinAccount
        Dim name As String = If(String.IsNullOrWhiteSpace(playerName), "Player", playerName.Trim())
        Return New LittleSkinAccount With {
            .Name = name,
            .Uuid = CreateOfflineUuid(name),
            .AccessToken = "0",
            .ClientToken = "",
            .ApiRoot = ""
        }
    End Function

    Public Shared Function CreateOfflineUuid(playerName As String) As String
        Dim bytes As Byte() = Encoding.UTF8.GetBytes("OfflinePlayer:" & playerName)
        Dim hash As Byte()
        Using md5 As MD5 = MD5.Create()
            hash = md5.ComputeHash(bytes)
        End Using
        hash(6) = CByte((hash(6) And &H0F) Or &H30)
        hash(8) = CByte((hash(8) And &H3F) Or &H80)
        Dim hex As String = Convert.ToHexString(hash).ToLowerInvariant()
        Return hex.Substring(0, 8) & "-" & hex.Substring(8, 4) & "-" & hex.Substring(12, 4) & "-" &
               hex.Substring(16, 4) & "-" & hex.Substring(20, 12)
    End Function
End Class
