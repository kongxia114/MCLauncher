Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Text.RegularExpressions

Friend Class DownloadInfo
    Public Property Url As String = ""
    Public Property Sha1 As String = ""
    Public Property Size As Long = -1
    Public Property RelativePath As String = ""
End Class

Friend Class AssetIndexInfo
    Inherits DownloadInfo

    Public Property Id As String = ""
End Class

Friend Class LaunchEnvironment
    Public Property OsName As String = "windows"
    Public Property OsArch As String = "x86_64"
    Public Property OsVersion As String = Environment.OSVersion.Version.ToString()
    Public Property Features As New Dictionary(Of String, Boolean)(StringComparer.OrdinalIgnoreCase) From {
        {"is_demo_user", False},
        {"has_custom_resolution", False},
        {"has_quick_plays_support", False},
        {"is_quick_play_singleplayer", False},
        {"is_quick_play_multiplayer", False},
        {"is_quick_play_realms", False}
    }

    Public Shared ReadOnly Current As LaunchEnvironment = CreateCurrent()

    Private Shared Function CreateCurrent() As LaunchEnvironment
        Dim env As New LaunchEnvironment()
        If RuntimeInformation.IsOSPlatform(OSPlatform.Windows) Then
            env.OsName = "windows"
        ElseIf RuntimeInformation.IsOSPlatform(OSPlatform.OSX) Then
            env.OsName = "osx"
        Else
            env.OsName = "linux"
        End If
        Select Case RuntimeInformation.ProcessArchitecture
            Case Architecture.X86
                env.OsArch = "x86"
            Case Architecture.Arm64
                env.OsArch = "arm64"
            Case Else
                env.OsArch = "x86_64"
        End Select
        env.OsVersion = Environment.OSVersion.Version.ToString()
        Return env
    End Function
End Class

Friend Class RuleSpec
    Public Property Action As String = ""
    Public Property OsName As String = ""
    Public Property OsArch As String = ""
    Public Property OsVersionPattern As String = ""
    Public Property Features As New Dictionary(Of String, Boolean)(StringComparer.OrdinalIgnoreCase)

    Public Function Matches(env As LaunchEnvironment) As Boolean
        If Not String.IsNullOrWhiteSpace(OsName) AndAlso Not String.Equals(OsName, env.OsName, StringComparison.OrdinalIgnoreCase) Then Return False
        If Not String.IsNullOrWhiteSpace(OsArch) AndAlso Not String.Equals(OsArch, env.OsArch, StringComparison.OrdinalIgnoreCase) Then Return False
        If Not String.IsNullOrWhiteSpace(OsVersionPattern) Then
            Try
                If Not Regex.IsMatch(env.OsVersion, OsVersionPattern) Then Return False
            Catch
                Return False
            End Try
        End If
        For Each feature In Features
            Dim actual As Boolean
            If Not env.Features.TryGetValue(feature.Key, actual) Then actual = False
            If actual <> feature.Value Then Return False
        Next
        Return True
    End Function
End Class

Friend Module RuleEvaluator
    Public Function IsAllowed(rules As List(Of RuleSpec), env As LaunchEnvironment) As Boolean
        If rules Is Nothing OrElse rules.Count = 0 Then Return True
        Dim allowed As Boolean = False
        For Each rule In rules
            If Not rule.Matches(env) Then Continue For
            If String.Equals(rule.Action, "allow", StringComparison.OrdinalIgnoreCase) Then
                allowed = True
            ElseIf String.Equals(rule.Action, "disallow", StringComparison.OrdinalIgnoreCase) Then
                allowed = False
            End If
        Next
        Return allowed
    End Function
End Module

Friend Class ArgumentSpec
    Public Property Values As New List(Of String)
    Public Property Rules As New List(Of RuleSpec)

    Public Function IsAllowed(env As LaunchEnvironment) As Boolean
        Return RuleEvaluator.IsAllowed(Rules, env)
    End Function
End Class

Friend Class LibrarySpec
    Public Property Name As String = ""
    Public Property Artifact As DownloadInfo
    Public Property NativeArtifact As DownloadInfo
    Public Property NativeClassifier As String = ""
    Public Property ExtractExcludes As New List(Of String)
    Public Property Rules As New List(Of RuleSpec)
    Public Property ClientRequired As Boolean = True

    Public ReadOnly Property Key As String
        Get
            Dim parts = Name.Split(":"c)
            Dim classifier As String = If(parts.Length >= 4, parts(3).Split("@"c)(0), "")
            Dim group As String = If(parts.Length > 0, parts(0), Name)
            Dim artifact As String = If(parts.Length > 1, parts(1), Name)
            If Not String.IsNullOrWhiteSpace(NativeClassifier) Then classifier = NativeClassifier
            Return group & ":" & artifact & ":" & classifier
        End Get
    End Property

    Public Function IsAllowed(env As LaunchEnvironment) As Boolean
        Return RuleEvaluator.IsAllowed(Rules, env)
    End Function
End Class

Friend Class ResolvedVersion
    Public Property Id As String = ""
    Public Property JarId As String = ""
    Public Property MainClass As String = ""
    Public Property Type As String = "release"
    Public Property Assets As String = ""
    Public Property AssetIndex As AssetIndexInfo
    Public Property Client As DownloadInfo
    Public Property JavaMajorVersion As Integer
    Public Property JavaMajorDeclared As Boolean
    Public Property Libraries As New List(Of LibrarySpec)
    Public Property JvmArguments As New List(Of ArgumentSpec)
    Public Property GameArguments As New List(Of ArgumentSpec)
    Public Property LegacyArguments As String = ""
    Public Property LoggingArgument As String = ""
    Public Property LoggingFile As DownloadInfo
    Public Property VersionDirectory As String = ""
    Public Property VersionJsonPath As String = ""
End Class

Friend Module VersionIdComparer
    Public Function SortNewestFirst(ids As IEnumerable(Of String)) As List(Of String)
        Return ids.OrderBy(Function(id) If(id.Length > 0 AndAlso Char.IsDigit(id(0)), 0, 1)).
            ThenByDescending(Function(id) ParseParts(id), New PartListComparer()).
            ThenBy(Function(id) id, StringComparer.OrdinalIgnoreCase).
            ToList()
    End Function

    Private Function ParseParts(id As String) As List(Of Integer)
        Dim result As New List(Of Integer)()
        For Each token In Regex.Split(id, "[^0-9]+")
            Dim value As Integer
            If Integer.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, value) Then result.Add(value)
        Next
        Return result
    End Function

    Private Class PartListComparer
        Implements IComparer(Of List(Of Integer))

        Public Function Compare(x As List(Of Integer), y As List(Of Integer)) As Integer Implements IComparer(Of List(Of Integer)).Compare
            If x Is Nothing AndAlso y Is Nothing Then Return 0
            If x Is Nothing Then Return -1
            If y Is Nothing Then Return 1
            For i As Integer = 0 To Math.Max(x.Count, y.Count) - 1
                Dim a As Integer = If(i < x.Count, x(i), 0)
                Dim b As Integer = If(i < y.Count, y(i), 0)
                If a <> b Then Return a.CompareTo(b)
            Next
            Return 0
        End Function
    End Class
End Module
