Imports System.Collections.Generic

''' <summary>游戏日志中转：后台进程输出与独立日志窗口之间的线程安全通道。</summary>
Public NotInheritable Class GameLogBus
    Private Const MaxBufferedLines As Integer = 5000
    Private Shared ReadOnly Gate As New Object()
    Private Shared ReadOnly Buffer As New List(Of String)()

    Public Shared Event LineReceived(line As String)

    Private Sub New()
    End Sub

    Public Shared Sub Publish(line As String)
        If line Is Nothing Then Return
        SyncLock Gate
            Buffer.Add(line)
            If Buffer.Count > MaxBufferedLines Then Buffer.RemoveRange(0, Buffer.Count - MaxBufferedLines)
        End SyncLock
        RaiseEvent LineReceived(line)
    End Sub

    Public Shared Function GetRecentLines() As List(Of String)
        SyncLock Gate
            Return New List(Of String)(Buffer)
        End SyncLock
    End Function

    Public Shared Sub Clear()
        SyncLock Gate
            Buffer.Clear()
        End SyncLock
    End Sub
End Class
