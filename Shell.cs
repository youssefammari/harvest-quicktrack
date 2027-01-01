using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
partial class Desktop {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr handle,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr handle,int id);
    void Reveal(){w.Show();w.Activate();Fit();}
    async void Exit(){
        if(busy||recordOperation){Notice("Wait for the current operation to finish.");return;}
        if(recording!=null){if(!Confirm("Stop and save the current recording before exiting?"))return;await StopRecordingAsync();}
        if(!RecordingActive)w.Close();
    }
    void Trigger(){if(DraftOpen){Reveal();return;}if(api!=null||preview){if(Find<System.Windows.Controls.StackPanel>("MainPanel").Visibility==Visibility.Visible)Run(()=>Toggle(false));else Reveal();}else Reveal();}
    void Shell(){
        var handle=new WindowInteropHelper(w).Handle;
        if(!preview){
            hotH=RegisterHotKey(handle,1,0x4003,0x48);hotT=RegisterHotKey(handle,2,0x4003,0x54);
            HwndSource.FromHwnd(handle).AddHook(Hook);
        }
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Show QuickTrack",null,(o,e)=>Reveal());
        menu.Items.Add("Start / stop Harvest timer",null,(o,e)=>Trigger());
        AddRecordingTray(menu);
        menu.Items.Add("Exit",null,(o,e)=>Exit());
        tray=new Forms.NotifyIcon{Text=preview?"QuickTrack preview":"Harvest QuickTrack",Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location),ContextMenuStrip=menu,Visible=true};
        tray.MouseClick+=(o,e)=>{if(e.Button==Forms.MouseButtons.Left)Reveal();};
        w.Closing+=(o,e)=>{if(busy||RecordingActive){e.Cancel=true;Notice(RecordingActive?"Stop and save the recording before closing QuickTrack.":"Finishing sync. Try again shortly.");}};
        w.Closed+=(o,e)=>{
            if(hotH)UnregisterHotKey(handle,1);if(hotT)UnregisterHotKey(handle,2);
            tray.Visible=false;tray.Dispose();menu.Dispose();if(api!=null)api.Dispose();
        };
    }
    IntPtr Hook(IntPtr handle,int msg,IntPtr parameter,IntPtr data,ref bool handled){
        if(msg==0x312){handled=true;if(parameter.ToInt32()==1){if(w.IsVisible)w.Hide();else Reveal();}else Trigger();}
        return IntPtr.Zero;
    }
}
