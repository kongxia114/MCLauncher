Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Threading.Tasks

Friend Class LibraryPreparationResult
    Public Property ClassPath As New List(Of String)
    Public Property NativeJars As New List(Of String)
    Public Property LibrariesDirectory As String = ""
    Public Property NativesDirectory As String = ""
End Class

Friend NotInheritable Class LibraryResolver
    Private Sub New()
    End Sub

    Public Shared Async Function PrepareAsync(minecraftRoot As String, version As ResolvedVersion,
                                              progress As IProgress(Of String)) As Task(Of LibraryPreparationResult)
        Dim env As LaunchEnvironment = LaunchEnvironment.Current
        Dim librariesRoot As String = Path.Combine(minecraftRoot, "libraries")
        Dim nativesDir As String = Path.Combine(version.VersionDirectory, "natives")
        Directory.CreateDirectory(librariesRoot)
        Dim result As New LibraryPreparationResult With {
            .LibrariesDirectory = librariesRoot,
            .NativesDirectory = nativesDir
        }
        Dim allowedLibraries As New List(Of LibrarySpec)()
        Dim winnerIndex As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        For Each library In version.Libraries
            If Not library.IsAllowed(env) Then Continue For
            Dim index As Integer
            If winnerIndex.TryGetValue(library.Key, index) Then
                ' 同名依赖以最后一个为准：Forge/PCL 生成的后置库会覆盖原版库。
                allowedLibraries(index) = library
            Else
                winnerIndex(library.Key) = allowedLibraries.Count
                allowedLibraries.Add(library)
            End If
        Next

        Dim seenClassPath As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim seenNativeJars As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        For Each library In allowedLibraries
            If library.Artifact IsNot Nothing Then
                Dim artifactPath As String = SafeCombine(librariesRoot, library.Artifact.RelativePath)
                Await DownloadHelper.EnsureFileAsync(library.Artifact.Url, artifactPath, library.Artifact.Sha1,
                                                     library.Artifact.Size, progress,
                                                     Path.GetFileName(artifactPath)).ConfigureAwait(False)
                If artifactPath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) AndAlso
                   seenClassPath.Add(artifactPath) Then
                    result.ClassPath.Add(artifactPath)
                End If
            End If

            If library.NativeArtifact IsNot Nothing Then
                Dim nativePath As String = SafeCombine(librariesRoot, library.NativeArtifact.RelativePath)
                Await DownloadHelper.EnsureFileAsync(library.NativeArtifact.Url, nativePath, library.NativeArtifact.Sha1,
                                                     library.NativeArtifact.Size, progress,
                                                     Path.GetFileName(nativePath)).ConfigureAwait(False)
                If seenNativeJars.Add(nativePath) Then result.NativeJars.Add(nativePath)
            End If
        Next

        If result.NativeJars.Count > 0 Then
            progress?.Report("解压 LWJGL 原生库...")
            ExtractNatives(result.NativeJars, nativesDir, version.Libraries)
        Else
            Directory.CreateDirectory(nativesDir)
        End If

        Return result
    End Function

    Private Shared Function SafeCombine(baseDirectory As String, relativePath As String) As String
        If String.IsNullOrWhiteSpace(relativePath) Then Throw New InvalidOperationException("库文件缺少路径。")
        Dim normalized As String = relativePath.Replace("/"c, Path.DirectorySeparatorChar).
            Replace("\"c, Path.DirectorySeparatorChar)
        Dim fullPath As String = Path.GetFullPath(Path.Combine(baseDirectory, normalized))
        Dim baseFull As String = Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
        If Not fullPath.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("非法的库文件路径：" & relativePath)
        End If
        Return fullPath
    End Function

    Private Shared Sub ExtractNatives(nativeJars As List(Of String), destination As String, libraries As List(Of LibrarySpec))
        Directory.CreateDirectory(destination)
        For Each oldFile In Directory.GetFiles(destination)
            File.Delete(oldFile)
        Next
        For Each oldDir In Directory.GetDirectories(destination)
            Directory.Delete(oldDir, True)
        Next

        For Each jarPath In nativeJars
            Dim library = libraries.FirstOrDefault(Function(l) l.NativeArtifact IsNot Nothing AndAlso
                                                              Path.GetFileName(l.NativeArtifact.RelativePath) =
                                                              Path.GetFileName(jarPath))
            Dim excludes = If(library IsNot Nothing, library.ExtractExcludes, New List(Of String) From {"META-INF/"})
            Using archive = ZipFile.OpenRead(jarPath)
                For Each entry In archive.Entries
                    If String.IsNullOrEmpty(entry.Name) Then Continue For
                    Dim entryName As String = entry.FullName.Replace("\"c, "/"c)
                    If excludes.Any(Function(prefix) entryName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) Then Continue For
                    Dim targetPath As String = Path.GetFullPath(Path.Combine(destination, entryName.Replace("/"c, Path.DirectorySeparatorChar)))
                    Dim destinationRoot As String = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
                    If Not targetPath.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase) Then Continue For
                    Directory.CreateDirectory(Path.GetDirectoryName(targetPath))
                    entry.ExtractToFile(targetPath, True)
                Next
            End Using
        Next
    End Sub
End Class
