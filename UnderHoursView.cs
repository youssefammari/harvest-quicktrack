using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Desktop {
    DatePicker underFrom,underTo;
    UnderHoursReport underReport;
    DaySnapshot underData;
    string underSource;

    void InitUnderHours(){
        underFrom=Find<DatePicker>("UnderFrom");underTo=Find<DatePicker>("UnderTo");
        InitUnderManual();
        foreach(var picker in new[]{underFrom,underTo}){
            picker.DisplayDateStart=new DateTime(1901,1,1);
            picker.SelectedDateChanged+=(o,e)=>ResetUnderHours();
            picker.DateValidationError+=(o,e)=>{e.ThrowException=false;((DatePicker)o).SelectedDate=null;ResetUnderHours();};
        }
        Bind("UnderHours",OpenUnderHours);
        Bind("UnderBack",()=>{if(underManualOpen){CloseUnderManual();Notice(null);}else CloseUnderHours();});
        Bind("UnderFind",()=>Run(SearchUnderHours));
        Bind("UnderExport",SaveUnderHours);
        Find<ListBox>("UnderList").AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((o,e)=>{
            var scroll=e.OriginalSource as ScrollViewer;
            if(scroll!=null)Find<DockPanel>("UnderHeadings").Margin=new Thickness(6,2,2+
                (scroll.ComputedVerticalScrollBarVisibility==Visibility.Visible?SystemParameters.VerticalScrollBarWidth:0),4);
        }));
        foreach(var name in new[]{"UnderZero","UnderWeekend"})Check(name).Click+=(o,e)=>DrawUnderHours();
    }
    void OpenUnderHours(){
        if(busy)return;
        Notice(null);Show("ProjectReportView",false);Show("UnderView",true);
        DateTime today=DateTime.Today;
        underFrom.DisplayDateEnd=underTo.DisplayDateEnd=today;
        underFrom.SelectedDate=new DateTime(today.Year,today.Month,1);underTo.SelectedDate=today;
        Find<ListBox>("UnderList").MaxHeight=Math.Max(100,Math.Min(220,SystemParameters.WorkArea.Height-535));
        ResetUnderHours();
    }
    void CloseUnderHours(){
        Notice(null);ResetUnderHours();
        Show("UnderView",false);Show("ProjectReportView",true);
    }
    void ResetUnderHours(){
        CloseUnderManual();Show("UnderFeedback",false);
        underReport=null;underData=null;underSource=null;
        Show("UnderResult",false);Show("UnderExport",false);
        Find<ListBox>("UnderList").ItemsSource=null;
        L("UnderStatus").Text="Both dates are included. Holidays and leave are not detected.";
    }
    async Task SearchUnderHours(){
        ResetUnderHours();
        DaySnapshot.Validate(underFrom.SelectedDate,underTo.SelectedDate,DateTime.Today);
        var from=underFrom.SelectedDate.Value.Date;var to=underTo.SelectedDate.Value.Date;
        L("UnderStatus").Text="Reading your time entries…";
        try{
            if(sampleReport){
                var sample=preview?s:Sample();
                underData=DaySnapshot.Build(from,to,sample.Entries,DateTimeOffset.Now);
                underSource="Sample data";
            }else{
                bool cached=false;
                try{
                    if(!verified){var company=await api.Verify();s.Configure(company,api.User);verified=true;}
                    var fresh=await DaySnapshot.Read(api,from,to);
                    s.LastDays=fresh;Persist();online=true;underData=fresh;
                }catch(Exception e){
                    if(!(e is System.Net.Http.HttpRequestException || e is TaskCanceledException))throw;
                    online=false;cached=true;
                    if(s.LastDays!=null && s.LastDays.Covers(from,to))underData=s.LastDays;
                    else if(s.LastReport!=null && s.LastReport.Items!=null && !String.IsNullOrEmpty(s.LastReport.From) && String.CompareOrdinal(s.LastReport.From,Workspace.Date(from))<=0 && String.CompareOrdinal(s.LastReport.To,Workspace.Date(to))>=0)
                        underData=DaySnapshot.Build(from,to,s.LastReport.Items,DateTimeOffset.Parse(s.LastReport.When,CultureInfo.InvariantCulture));
                    else throw new Problem("Offline. Reconnect to search the entire date range.");
                }
                var at=DateTimeOffset.Parse(underData.When,CultureInfo.InvariantCulture);
                underSource=(cached?"Offline snapshot":"Harvest")+" · "+at.ToString("yyyy-MM-dd HH:mm");
                if(s.Queue.Count>0||s.Local!=null)underSource+=" · Unsynced changes excluded";
            }
            if(underData.Running.Any(x=>String.CompareOrdinal(x,Workspace.Date(from))>=0 && String.CompareOrdinal(x,Workspace.Date(to))<=0))
                underSource+=" · Includes running time at capture";
            DrawUnderHours();
        }catch{ResetUnderHours();throw;}
    }
    void DrawUnderHours(){
        if(underData==null)return;
        var result=new UnderHoursReport(underData,underFrom.SelectedDate.Value,underTo.SelectedDate.Value,
            Check("UnderWeekend").IsChecked==true,Check("UnderZero").IsChecked==true,underSource);
        int n=result.Days.Count;
        underReport=result;Show("UnderResult",true);Show("UnderExport",true);
        Show("UnderGrid",n>0);Show("UnderEmpty",n==0);
        L("UnderCount").Text=n+(n==1?" day under 8h":" days under 8h");
        L("UnderMissing").Text=ShortDay.Format(result.TotalMissing)+" missing";
        L("UnderEmpty").Text="No days under eight hours match these filters.";
        L("UnderStatus").Text=result.Source+(result.Through==DateTime.Today?" · Today is still in progress":"");
        var list=Find<ListBox>("UnderList");
        var selected=new System.Collections.Generic.HashSet<DateTime>(list.SelectedItems.Cast<ShortDay>().Select(d=>d.Date));
        list.ItemsSource=result.Days;
        foreach(var day in result.Days.Where(d=>selected.Contains(d.Date)))list.SelectedItems.Add(day);
        Show("UnderSelection",n>0);UpdateUnderSelection();
        if(n>0)list.ScrollIntoView(result.Days[0]);
    }
    void SaveUnderHours(){
        if(underReport==null||busy)return;
        var dialog=new SaveFileDialog{Title="Save days under eight hours",Filter="Excel workbook (*.xlsx)|*.xlsx",DefaultExt=".xlsx",AddExtension=true,OverwritePrompt=true,
            FileName=(sampleReport?"Sample-":"")+"Under-8h-"+Workspace.Date(underReport.From)+"-to-"+Workspace.Date(underReport.Through)+".xlsx"};
        if(dialog.ShowDialog(w)!=true)return;
        try{ExcelExport.SaveDays(underReport,dialog.FileName);Notice("Saved "+System.IO.Path.GetFileName(dialog.FileName));}
        catch(Exception ex){Store.Log(ex.GetType().Name);Notice("Could not save the report. Close the file or choose another folder.");}
    }
}
