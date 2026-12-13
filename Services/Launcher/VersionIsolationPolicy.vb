Imports System.IO
Imports System.Linq

''' <summary>根据版本内容和版本专属数据决定是否启用版本隔离。</summary>
Friend NotInheritable Class VersionIsolationPolicy
    Private Shared ReadOnly DataDirectories As String() = {
        "mods", "config", "resourcepacks", "shaderpacks", "saves", "datapacks"
    }
    Private Shared ReadOnly DataFiles As String() = {"options.txt", "servers.dat"}

    Private Shared ReadOnly ModLoaderPrefixes As String() = {
        "net.minecraftforge:", "net.neoforged:", "net.fabricmc:", "org.quiltmc:", "optifine:"
    }

    Private Sub New()
    End Sub

    Public Shared Function ShouldIsolate(version As ResolvedVersion, settings As LauncherSettings) As Boolean
        If version Is Nothing OrElse settings Is Nothing Then Return False
        If Not settings.AutoVersionIsolation Then Return settings.SaveToVersion
        If HasVersionSpecificData(version.VersionDirectory) Then Return True
        Return IsModdedVersion(version)
    End Function

    Private Shared Function HasVersionSpecificData(versionDirectory As String) As Boolean
        If String.IsNullOrWhiteSpace(versionDirectory) OrElse Not Directory.Exists(versionDirectory) Then Return False
        For Each name In DataDirectories
            If Directory.Exists(Path.Combine(versionDirectory, name)) Then Return True
        Next
        For Each name In DataFiles
            If File.Exists(Path.Combine(versionDirectory, name)) Then Return True
        Next
        Return False
    End Function

    Private Shared Function IsModdedVersion(version As ResolvedVersion) As Boolean
        If version.Libraries Is Nothing Then Return False
        Return version.Libraries.Any(
            Function(library) library IsNot Nothing AndAlso
                               Not String.IsNullOrWhiteSpace(library.Name) AndAlso
                               ModLoaderPrefixes.Any(
                                   Function(prefix) library.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
    End Function
End Class
