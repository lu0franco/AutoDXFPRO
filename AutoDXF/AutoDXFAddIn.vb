Imports System
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports Inventor

<Guid("B7E2A914-4C3D-4E5F-9A12-8F0D3E1A5C71")>
<ComVisible(True)>
Public Class AutoDXFAddIn
    Implements ApplicationAddInServer

    Private Const CLIENT_ID As String = "{B7E2A914-4C3D-4E5F-9A12-8F0D3E1A5C71}"
    Private Const TARGET_TAB_NAME As String = "TECNIA"
    Private Const FALLBACK_TAB_NAME As String = "TECNICA"
    Private Const TARGET_PANEL_NAME As String = "tratamiento de MC"
    Private Const TARGET_PANEL_INTERNAL As String = "TECNIA_Panel_TratamientoMC"
    Private Const BUTTON_INTERNAL_NAME As String = "AutoDXF_OpenWindow"

    Private _inventor As Inventor.Application
    Private _btnExportDxf As ButtonDefinition
    Private _appEvents As ApplicationEvents
    Private _uiEvents As UserInterfaceEvents

    <StructLayout(LayoutKind.Sequential)>
    Private Structure PICTDESC_ICON
        Public cbSizeOfStruct As Integer
        Public picType As Integer
        Public hicon As IntPtr
        Public reserved As IntPtr
    End Structure

    <DllImport("oleaut32.dll", PreserveSig:=False)>
    Private Shared Function OleCreatePictureIndirect(
        ByRef pictdesc As PICTDESC_ICON,
        ByRef iid As Guid,
        <MarshalAs(UnmanagedType.Bool)> fOwn As Boolean
    ) As <MarshalAs(UnmanagedType.Interface)> Object
    End Function

    Private NotInheritable Class AxHostConverter
        Inherits System.Windows.Forms.AxHost

        Private Sub New()
            MyBase.New(String.Empty)
        End Sub

        Public Shared Function ImageToPictureDisp(img As Image) As Object
            Return GetIPictureDispFromPicture(img)
        End Function
    End Class

    Public Sub Activate(addInSiteObject As ApplicationAddInSite, firstTime As Boolean) Implements ApplicationAddInServer.Activate
        _inventor = addInSiteObject.Application

        Dim stdIcon As Object = LoadIconPictureDisp("AutoDXF_16.png", 16)
        Dim largeIcon As Object = LoadIconPictureDisp("AutoDXF_32.png", 32)

        Dim controlDefs = _inventor.CommandManager.ControlDefinitions
        _btnExportDxf = controlDefs.AddButtonDefinition(
            "AutoDXF Export Pro",
            BUTTON_INTERNAL_NAME,
            CommandTypesEnum.kQueryOnlyCmdType,
            CLIENT_ID,
            "Exportar desarrollos de chapa metálica a DXF y DWG",
            "AutoDXF Export Pro",
            stdIcon,
            largeIcon
        )

        AddHandler _btnExportDxf.OnExecute, AddressOf OnOpenMainWindow

        _appEvents = _inventor.ApplicationEvents
        _uiEvents = _inventor.UserInterfaceManager.UserInterfaceEvents
        AddHandler _appEvents.OnReady, AddressOf OnInventorReady
        AddHandler _uiEvents.OnResetRibbonInterface, AddressOf OnResetRibbonInterface

        If firstTime Then
            ' Si el otro add-in ya creó la pestaña TECNIA, agregamos el botón de inmediato;
            ' si aún no se cargó, OnInventorReady lo ubicará cuando terminen de cargar todos los add-ins.
            AddToRibbon(createTabIfMissing:=False)
        End If
    End Sub

    Private Sub OnInventorReady(beforeOrAfter As EventTimingEnum, context As NameValueMap, ByRef handlingCode As HandlingCodeEnum)
        If beforeOrAfter = EventTimingEnum.kAfter Then
            AddToRibbon(createTabIfMissing:=True)
        End If
    End Sub

    Private Sub OnResetRibbonInterface(context As NameValueMap)
        AddToRibbon(createTabIfMissing:=True)
    End Sub

    Private Sub AddToRibbon(createTabIfMissing As Boolean)
        Try
            If _inventor Is Nothing OrElse _btnExportDxf Is Nothing Then Return

            Dim uiMgr = _inventor.UserInterfaceManager
            Dim asmRibbon = uiMgr.Ribbons("Assembly")
            Dim targetTab As RibbonTab = FindRibbonTab(asmRibbon, TARGET_TAB_NAME)

            If targetTab Is Nothing Then
                targetTab = FindRibbonTab(asmRibbon, FALLBACK_TAB_NAME)
            End If

            If targetTab Is Nothing Then
                If Not createTabIfMissing Then Return
                targetTab = asmRibbon.RibbonTabs.Add(TARGET_TAB_NAME, "id_Tab_TECNIA", CLIENT_ID)
            End If

            Dim targetPanel As RibbonPanel = FindRibbonPanel(targetTab, TARGET_PANEL_NAME, TARGET_PANEL_INTERNAL)
            If targetPanel Is Nothing Then
                targetPanel = targetTab.RibbonPanels.Add(TARGET_PANEL_NAME, TARGET_PANEL_INTERNAL, CLIENT_ID)
            End If

            If Not PanelContainsButton(targetPanel, BUTTON_INTERNAL_NAME) Then
                targetPanel.CommandControls.AddButton(_btnExportDxf, True)
            End If
        Catch ex As Exception
            Logger.Write($"Error al agregar botón al Ribbon ({TARGET_TAB_NAME} / {TARGET_PANEL_NAME}): {ex.Message}")
        End Try
    End Sub

    Private Shared Function FindRibbonTab(ribbon As Ribbon, nameToMatch As String) As RibbonTab
        For Each tab As RibbonTab In ribbon.RibbonTabs
            If MatchesName(tab.DisplayName, nameToMatch) OrElse MatchesName(tab.InternalName, nameToMatch) Then
                Return tab
            End If
        Next
        Return Nothing
    End Function

    Private Shared Function FindRibbonPanel(tab As RibbonTab, displayName As String, internalName As String) As RibbonPanel
        For Each pnl As RibbonPanel In tab.RibbonPanels
            If MatchesName(pnl.DisplayName, displayName) OrElse MatchesName(pnl.InternalName, internalName) OrElse MatchesName(pnl.InternalName, displayName) Then
                Return pnl
            End If
        Next
        Return Nothing
    End Function

    Private Shared Function PanelContainsButton(panel As RibbonPanel, buttonInternalName As String) As Boolean
        For Each ctrl As CommandControl In panel.CommandControls
            Try
                If ctrl.ControlDefinition IsNot Nothing AndAlso
                   String.Equals(ctrl.ControlDefinition.InternalName, buttonInternalName, StringComparison.OrdinalIgnoreCase) Then
                    Return True
                End If
            Catch
            End Try
        Next
        Return False
    End Function

    Private Shared Function MatchesName(candidate As String, target As String) As Boolean
        If String.IsNullOrWhiteSpace(candidate) OrElse String.IsNullOrWhiteSpace(target) Then Return False
        Return String.Equals(candidate.Trim(), target.Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function LoadIconPictureDisp(resourceFileName As String, size As Integer) As Object
        Try
            Using bmp As Bitmap = LoadEmbeddedBitmapOrFallback(resourceFileName, size)
                Try
                    Dim hIcon As IntPtr = bmp.GetHicon()
                    Dim pd As New PICTDESC_ICON With {
                        .cbSizeOfStruct = Marshal.SizeOf(GetType(PICTDESC_ICON)),
                        .picType = 3,
                        .hicon = hIcon,
                        .reserved = IntPtr.Zero
                    }
                    Dim iidPictureDisp As New Guid("7BF80981-BF32-101A-8BBB-00AA00300CAB")
                    Return OleCreatePictureIndirect(pd, iidPictureDisp, True)
                Catch
                    Return AxHostConverter.ImageToPictureDisp(bmp)
                End Try
            End Using
        Catch ex As Exception
            Logger.Write($"No se pudo cargar el ícono {resourceFileName}: {ex.Message}")
            Return Nothing
        End Try
    End Function

    Private Shared Function LoadEmbeddedBitmapOrFallback(resourceFileName As String, size As Integer) As Bitmap
        Dim asm = Assembly.GetExecutingAssembly()
        For Each resName In asm.GetManifestResourceNames()
            If resName.EndsWith(resourceFileName, StringComparison.OrdinalIgnoreCase) Then
                Using s As Stream = asm.GetManifestResourceStream(resName)
                    If s IsNot Nothing Then
                        Using loaded As New Bitmap(s)
                            If loaded.Width = size AndAlso loaded.Height = size Then
                                Return New Bitmap(loaded)
                            End If
                            Return New Bitmap(loaded, size, size)
                        End Using
                    End If
                End Using
            End If
        Next

        ' Fallback vectorial si no se encuentra el recurso incrustado
        Dim bmp As New Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.Clear(System.Drawing.Color.Transparent)
            Using bgBrush As New SolidBrush(System.Drawing.Color.FromArgb(28, 52, 82))
                g.FillRectangle(bgBrush, 1, 1, size - 2, size - 2)
            End Using
            Using accentBrush As New SolidBrush(System.Drawing.Color.FromArgb(249, 115, 22))
                g.FillRectangle(accentBrush, size \ 3, size \ 2, size - (size \ 3) - 2, (size \ 2) - 2)
            End Using
        End Using
        Return bmp
    End Function

    Private Sub OnOpenMainWindow(context As NameValueMap)
        Dim win As New MainWindow(_inventor)
        win.Show()
    End Sub

    Public Sub Deactivate() Implements ApplicationAddInServer.Deactivate
        If _appEvents IsNot Nothing Then
            RemoveHandler _appEvents.OnReady, AddressOf OnInventorReady
            _appEvents = Nothing
        End If
        If _uiEvents IsNot Nothing Then
            RemoveHandler _uiEvents.OnResetRibbonInterface, AddressOf OnResetRibbonInterface
            _uiEvents = Nothing
        End If
        If _btnExportDxf IsNot Nothing Then
            RemoveHandler _btnExportDxf.OnExecute, AddressOf OnOpenMainWindow
            _btnExportDxf = Nothing
        End If
        _inventor = Nothing
        GC.Collect()
        GC.WaitForPendingFinalizers()
    End Sub

    Public Sub ExecuteCommand(commandID As Integer) Implements ApplicationAddInServer.ExecuteCommand
    End Sub

    Public ReadOnly Property Automation As Object Implements ApplicationAddInServer.Automation
        Get
            Return Nothing
        End Get
    End Property
End Class
