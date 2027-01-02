using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
partial class Desktop {
    bool exiting;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr handle,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr handle,int id);
    void Reveal(){w.Show();w.Activate();Fit();}
    async void Exit(){
        try{SaveSimpleDraft();}catch{Notice("Your report edits could not be saved. Check local storage before exiting.");return;}
        if(busy||recordOperation){Notice("Wait for the current operation to finish.");return;}
        if(recording!=null){if(!Confirm("Stop and save the current recording before exiting?"))return;await StopRecordingAsync();}
        exiting=true;await StopAssistant();if(!RecordingActive)w.Close();else exiting=false;
    }
    void Trigger(){if(DraftOpen){Reveal();return;}if(api!=null||preview){if(Find<System.Windows.Controls.StackPanel>("MainPanel").Visibility==Visibility.Visible)Run(()=>Toggle(false));else Reveal();}else Reveal();}
    void Shell(){
        var handle=new WindowInteropHelper(w).Handle;
        if(!preview){
            hotH=RegisterHotKey(handle,1,0x4003,0x48);hotT=RegisterHotKey(handle,2,0x4003,0x54);
            ConfigureRecordingHotkeys();
            HwndSource.FromHwnd(handle).AddHook(Hook);
        }
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Show QuickTrack",null,(o,e)=>Reveal());
        menu.Items.Add("Start / stop Harvest timer",null,(o,e)=>Trigger());
        AddRecordingTray(menu);
        menu.Items.Add("Exit",null,(o,e)=>Exit());
        tray=new Forms.NotifyIcon{Text=preview?"QuickTrack preview":"Harvest QuickTrack",Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location),ContextMenuStrip=menu,Visible=true};
        tray.MouseClick+=(o,e)=>{if(e.Button==Forms.MouseButtons.Left)Reveal();};
        w.Closing+=(o,e)=>{if(!preview&&!exiting&&s.Recording.CloseToTray){e.Cancel=true;w.Hide();return;}if(busy||RecordingActive||AssistantBusy){e.Cancel=true;Notice(RecordingActive?"Stop and save the recording before closing QuickTrack.":"Use Exit from the tray to finish local work and quit.");}};
        w.Closed+=(o,e)=>{
            if(hotH)UnregisterHotKey(handle,1);if(hotT)UnregisterHotKey(handle,2);
            if(recordingKeys!=null)recordingKeys.Dispose();
            tray.Visible=false;tray.Dispose();menu.Dispose();if(api!=null)api.Dispose();
        };
    }
    IntPtr Hook(IntPtr handle,int msg,IntPtr parameter,IntPtr data,ref bool handled){
        if(msg==0x312){handled=true;int id=parameter.ToInt32();if(id==1){if(w.IsVisible)w.Hide();else Reveal();}else if(id==2)Trigger();else if(id==3){if(!RecordingActive){Reveal();OpenRecorder();StartRecording();}}else if(id==4)ToggleRecordingPause();else if(id==5)StopRecording();}
        return IntPtr.Zero;
    }
}
