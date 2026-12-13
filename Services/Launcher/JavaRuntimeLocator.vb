Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks

Friend Class JavaRuntimeCandidate
    Public Property Path As String = ""
    Public Property MajorVersion As Integer
    Public Property Bitness As Integer
    Public Property DisplayText As String = ""

    Public Overrides Function ToString() As String
        If Not String.IsNullOrWhiteSpace(DisplayText) Then Return DisplayText
        If MajorVersion > 0 Then
            Dim bits As String = If(Bitness > 0, "（" & Bitness & " 位）", "")
            Return "Java " & MajorVersion & bits & "  " & Path
        End If
        Return Path
    End Function
End Class

''' <summary>扫描本机 Java，并在“自动选择”时按版本要求挑选合适的 Java。</summary>
Friend NotInheritable Class JavaRuntimeLocator
    Private Sub New()
    End Sub

    Public Shared Function FindJavaExecutables(Optional configuredPath As String = "") As List(Of String)
        Dim result As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        AddJava(result, seen, configuredPath)

        Dim javaHome As String = Environment.GetEnvironmentVariable("JAVA_HOME")
        If Not String.IsNullOrWhiteSpace(javaHome) Then AddJava(result, seen, IO.Path.Combine(javaHome, "bin", "java.exe"))

        Dim roots As String() = {
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Java"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Eclipse Adoptium"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Eclipse Foundation"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Zulu"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BellSoft"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Amazon Corretto"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Java"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Eclipse Adoptium"),
            IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".jdks")
        }
        For Each root In roots
            Try
                If Not Directory.Exists(root) Then Continue For
                AddJava(result, seen, IO.Path.Combine(root, "bin", "java.exe"))
                For Each folder In Directory.GetDirectories(root)
                    AddJava(result, seen, IO.Path.Combine(folder, "bin", "java.exe"))
                Next
            Catch
            End Try
        Next
        Return result
    End Function

    Public Shared Async Function ScanAsync(Optional configuredPath As String = "") As Task(Of List(Of JavaRuntimeCandidate))
        Dim paths As List(Of String) = FindJavaExecutables(configuredPath)
        Dim tasks As New List(Of Task(Of JavaRuntimeCandidate))()
        For Each path In paths
            tasks.Add(ProbeCandidateAsync(path))
        Next
        If tasks.Count = 0 Then Return New List(Of JavaRuntimeCandidate)()
        Dim scanned = Await Task.WhenAll(tasks).ConfigureAwait(False)
        Return scanned.
            Where(Function(item) item IsNot Nothing).
            OrderByDescending(Function(item) item.MajorVersion).
            ThenByDescending(Function(item) item.Bitness).
            ThenBy(Function(item) item.Path, StringComparer.OrdinalIgnoreCase).
            ToList()
    End Function

    Private Shared Async Function ProbeCandidateAsync(path As String) As Task(Of JavaRuntimeCandidate)
        Dim info As JavaRuntimeInfo = Await JavaRuntimeProbe.ProbeAsync(path).ConfigureAwait(False)
        Return New JavaRuntimeCandidate With {
            .Path = path,
            .MajorVersion = info.MajorVersion,
            .Bitness = info.Bitness
        }
    End Function

    ''' <summary>根据版本 JSON 声明或版本号推断所需 Java 主版本。</summary>
    Public Shared Function InferRequiredJava(version As ResolvedVersion) As Integer
        If version.JavaMajorDeclared AndAlso version.JavaMajorVersion > 0 Then Return version.JavaMajorVersion
        Dim match = Regex.Match(version.Id, "^(\d+)\.(\d+)(?:\.(\d+))?")
        If Not match.Success Then Return 0
        Dim major As Integer = Integer.Parse(match.Groups(1).Value)
        Dim minor As Integer = Integer.Parse(match.Groups(2).Value)
        Dim patch As Integer
        If match.Groups(3).Success Then Integer.TryParse(match.Groups(3).Value, patch)
        If major >= 26 Then Return 25
        If major = 1 Then
            If minor >= 21 Then Return 21
            If minor = 20 AndAlso patch >= 5 Then Return 21
            If minor >= 17 Then Return 17
            Return 8
        End If
        Return 0
    End Function

    Public Shared Async Function ResolveJavaAsync(version As ResolvedVersion, configuredPath As String,
                                                  progress As IProgress(Of String)) As Task(Of String)
        Dim required As Integer = InferRequiredJava(version)
        If Not String.IsNullOrWhiteSpace(configuredPath) AndAlso File.Exists(configuredPath) Then
            Dim normalized As String = NormalizeJavaPath(configuredPath)
            Dim info As JavaRuntimeInfo = Await JavaRuntimeProbe.ProbeAsync(normalized).ConfigureAwait(False)
            Dim wrongBitness As Boolean = Environment.Is64BitOperatingSystem AndAlso info.Bitness = 32
            If Not wrongBitness AndAlso (required <= 0 OrElse info.MajorVersion <= 0 OrElse
                                          JavaRuntimeProbe.IsCompatible(required, info.MajorVersion)) Then
                Return normalized
            End If
            If wrongBitness Then
                progress?.Report("配置的 Java 为 32 位，正在自动查找 64 位 Java...")
            Else
                progress?.Report("配置的 Java " & info.MajorVersion & " 与版本要求 Java " & required & " 不匹配，自动查找合适的 Java...")
            End If
        End If

        Dim candidates = Await ScanAsync().ConfigureAwait(False)
        Dim usable = candidates.Where(Function(item) item.MajorVersion > 0 AndAlso
                                                 JavaRuntimeProbe.IsCompatible(required, item.MajorVersion)).ToList()
        If usable.Count = 0 Then
            Dim available As String = If(candidates.Count = 0, "未发现 Java",
                String.Join("；", candidates.Select(Function(item) item.ToString())))
            Throw New InvalidOperationException("未找到兼容 " & version.Id & " 的 Java（需要 Java " &
                                                If(required > 0, required.ToString(), "未知") & "）。" & vbCrLf &
                                                "已发现：" & available & vbCrLf &
                                                "请在设置中点击「扫描」并手动选择 Java。")
        End If

        Dim chosen As JavaRuntimeCandidate
        If required = 8 Then
            chosen = usable.OrderBy(Function(item) If(item.MajorVersion = 8, 0, 1)).
                            ThenByDescending(Function(item) item.Bitness).First()
        ElseIf required > 0 Then
            chosen = usable.OrderBy(Function(item) Math.Abs(item.MajorVersion - required)).
                            ThenByDescending(Function(item) item.Bitness).First()
        Else
            chosen = usable.OrderByDescending(Function(item) item.MajorVersion).
                            ThenByDescending(Function(item) item.Bitness).First()
        End If
        progress?.Report("自动选择 " & chosen.ToString())
        Return chosen.Path
    End Function

    Public Shared Function NormalizeJavaPath(path As String) As String
        If String.Equals(IO.Path.GetFileName(path), "javaw.exe", StringComparison.OrdinalIgnoreCase) Then
            Dim consolePath As String = IO.Path.Combine(IO.Path.GetDirectoryName(path), "java.exe")
            If File.Exists(consolePath) Then Return consolePath
        End If
        Return path
    End Function

    Private Shared Sub AddJava(paths As List(Of String), seen As HashSet(Of String), path As String)
        If String.IsNullOrWhiteSpace(path) Then Return
        Dim normalized As String = NormalizeJavaPath(path)
        If Not File.Exists(normalized) Then Return
        If seen.Add(normalized) Then paths.Add(normalized)
    End Sub

    Public Shared Function CreateAutoOption() As JavaRuntimeCandidate
        Return New JavaRuntimeCandidate With {.Path = "", .DisplayText = "自动选择（启动时匹配版本）"}
    End Function
End Class
