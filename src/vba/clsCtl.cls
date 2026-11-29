Option Explicit
' Ereignis-Adapter fuer zur Laufzeit erzeugte Steuerelemente. Leitet Ereignisse an modUI.Dispatch weiter.

Public Host As Object
Public Action As String
Public Arg As String

Public WithEvents Btn As MSForms.CommandButton
Public WithEvents Lst As MSForms.ListBox
Public WithEvents Cbo As MSForms.ComboBox
Public WithEvents Txt As MSForms.TextBox
Public WithEvents Chk As MSForms.CheckBox
Public WithEvents Lbl As MSForms.Label
Public WithEvents Img As MSForms.Image

Private Sub Btn_Click()
    modUI.Dispatch Host, Action, Arg
End Sub

Private Sub Lbl_Click()
    modUI.Dispatch Host, Action, Arg
End Sub

Private Sub Lst_Click()
    If Not modUI.Loading Then modUI.Dispatch Host, Action, Arg
End Sub

Private Sub Cbo_Change()
    If Not modUI.Loading Then modUI.Dispatch Host, Action, Arg
End Sub

Private Sub Txt_Change()
    If Not modUI.Loading Then modUI.Dispatch Host, Action, Arg
End Sub

Private Sub Chk_Click()
    If Not modUI.Loading Then modUI.Dispatch Host, Action, Arg
End Sub

Private Sub Img_MouseDown(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    modScrDialog.SigMouse "DOWN", X, Y
End Sub

Private Sub Img_MouseMove(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    If Button = 1 Then modScrDialog.SigMouse "MOVE", X, Y
End Sub

Private Sub Img_MouseUp(ByVal Button As Integer, ByVal Shift As Integer, ByVal X As Single, ByVal Y As Single)
    modScrDialog.SigMouse "UP", X, Y
End Sub
