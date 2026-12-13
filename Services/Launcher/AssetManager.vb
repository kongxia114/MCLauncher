Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Threading.Tasks

Friend Class AssetPreparationResult
    Public Property AssetsDirectory As String = ""
    Public Property AssetIndexId As String = ""
    Public Property AssetIndexPath As String = ""
    Public Property LoggingConfigurationPath As String = ""
End Class

Friend NotInheritable Class AssetManager
    Private Sub New()
    End Sub

    Public Shared Async Function PrepareAsync(minecraftRoot As String, version As ResolvedVersion,
                                              progress As IProgress(Of String)) As Task(Of AssetPreparationResult)
        Dim assetsRoot As String = Path.Combine(minecraftRoot, "assets")
        Dim indexesDir As String = Path.Combine(assetsRoot, "indexes")
        Directory.CreateDirectory(indexesDir)

        Dim assetIndexId As String = If(version.AssetIndex IsNot Nothing, version.AssetIndex.Id, version.Assets)
        If String.IsNullOrWhiteSpace(assetIndexId) Then assetIndexId = version.Assets
        If Not String.IsNullOrWhiteSpace(assetIndexId) AndAlso Not IsSafeFileComponent(assetIndexId) Then
            Throw New InvalidOperationException("版本 JSON 包含非法的资源索引名称。")
        End If
        If String.Equals(assetIndexId, "legacy", StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(assetIndexId, "pre-1.6", StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("当前启动核心尚未适配 1.7.2 及更早版本的虚拟资源目录，暂不支持启动该版本。")
        End If
        Dim indexPath As String = ""
        If Not String.IsNullOrWhiteSpace(assetIndexId) Then
            indexPath = Path.Combine(indexesDir, assetIndexId & ".json")
            If version.AssetIndex IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(version.AssetIndex.Url) Then
                Await DownloadHelper.EnsureFileAsync(version.AssetIndex.Url, indexPath, version.AssetIndex.Sha1,
                                                     version.AssetIndex.Size, progress,
                                                     "资源索引 " & assetIndexId).ConfigureAwait(False)
            ElseIf Not File.Exists(indexPath) Then
                Throw New InvalidOperationException("版本缺少资源索引，且没有可用的下载地址。")
            End If
        End If

        Dim loggingPath As String = ""
        If version.LoggingFile IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(version.LoggingArgument) AndAlso
           Not String.IsNullOrWhiteSpace(version.LoggingFile.Url) Then
            Dim logsDir As String = Path.Combine(assetsRoot, "log_configs")
            Directory.CreateDirectory(logsDir)
            Dim logId As String = If(String.IsNullOrWhiteSpace(version.LoggingFile.RelativePath),
                                     "client-log4j.xml", Path.GetFileName(version.LoggingFile.RelativePath))
            If String.IsNullOrWhiteSpace(logId) OrElse Not IsSafeFileComponent(logId) Then logId = "client-log4j.xml"
            loggingPath = Path.Combine(logsDir, logId)
            Await DownloadHelper.EnsureFileAsync(version.LoggingFile.Url, loggingPath, version.LoggingFile.Sha1,
                                                 version.LoggingFile.Size, progress,
                                                 "日志配置").ConfigureAwait(False)
        End If

        Return New AssetPreparationResult With {
            .AssetsDirectory = assetsRoot,
            .AssetIndexId = assetIndexId,
            .AssetIndexPath = indexPath,
            .LoggingConfigurationPath = loggingPath
        }
    End Function

    Private Shared Function IsSafeFileComponent(value As String) As Boolean
        If String.IsNullOrWhiteSpace(value) OrElse value = "." OrElse value = ".." Then Return False
        If value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse value.Contains("\") OrElse value.Contains("/") Then
            Return False
        End If
        Return True
    End Function
End Class
