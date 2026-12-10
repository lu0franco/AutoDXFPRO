Imports System
Imports System.IO

Public Class Logger
    Private Shared ReadOnly _logPath As String = Path.Combine(Path.GetTempPath(), "AutoDXF", "AutoDXF.log")
    Private Shared ReadOnly _lockObj As New Object()

    Public Shared Sub Clear()
        SyncLock _lockObj
            Try
                Dim dir = Path.GetDirectoryName(_logPath)
                If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
                File.WriteAllText(_logPath, String.Empty)
            Catch
            End Try
        End SyncLock
    End Sub

    Public Shared Sub Write(message As String)
        SyncLock _lockObj
            Try
                Dim dir = Path.GetDirectoryName(_logPath)
                If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
                File.AppendAllText(_logPath, $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}")
            Catch
            End Try
        End SyncLock
    End Sub
End Class
