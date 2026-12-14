' 本地构建默认使用空 Key。
' GitHub Actions 构建会生成 Services/GeneratedSecrets.vb 并通过
' -p:PhpApiKeyInjected=true 排除本文件。
Friend NotInheritable Class BuildSecrets
    Public Const PhpApiKey As String = ""

    Private Sub New()
    End Sub
End Class
