using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

// Runtime XLSX export using the Windows .NET libraries. No Excel installation required.
static partial class ExcelExport {
    const string Schema="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string Relations="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const string Package="http://schemas.openxmlformats.org/package/2006/relationships";
    const string Types="application/vnd.openxmlformats-officedocument.spreadsheetml.";
    static string Escape(string text){
        return System.Security.SecurityElement.Escape(new string((text??"").Where(c=>XmlConvert.IsXmlChar(c)).ToArray()));
    }
    static string Text(string cell,string value,int style=0){
        return "<c r='"+cell+"' s='"+style+"' t='inlineStr'><is><t xml:space='preserve'>"+Escape(value)+"</t></is></c>";
    }
    static string Num(string cell,double value,int style=0,string formula=null){
        return "<c r='"+cell+"' s='"+style+"'>"+(formula==null?"":"<f>"+Escape(formula)+"</f>")+"<v>"+value.ToString("R",CultureInfo.InvariantCulture)+"</v></c>";
    }
    static string Row(int row,string cells,int height=21){return "<row r='"+row+"' ht='"+height+"' customHeight='1'>"+cells+"</row>";}
    static void Part(ZipArchive zip,string path,string xml){
        using(var output=new StreamWriter(zip.CreateEntry(path).Open(),new UTF8Encoding(false)))
            output.Write("<?xml version='1.0' encoding='UTF-8' standalone='yes'?>"+xml);
    }
    public static void Save(ProjectReport report,string path){
        WriteSheets(path,report.Names.Concat(new[]{"Entries"}).ToArray(),i=>Sheet(report,i));
    }
    static void WriteSheets(string path,string[] names,Func<int,string> sheetXml){
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))
            using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
                string types="<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='xml' ContentType='application/xml'/><Override PartName='/xl/workbook.xml' ContentType='"+Types+"sheet.main+xml'/><Override PartName='/xl/styles.xml' ContentType='"+Types+"styles+xml'/>";
                string book="<workbook xmlns='"+Schema+"' xmlns:r='"+Relations+"'><sheets>";
                string rels="<Relationships xmlns='"+Package+"'><Relationship Id='style' Type='"+Relations+"/styles' Target='styles.xml'/>";
                for(int i=0;i<names.Length;i++){
                    string id=(i+1).ToString(),sheet="worksheets/sheet"+id+".xml";
                    string name=names[i];
                    types+="<Override PartName='/xl/"+sheet+"' ContentType='"+Types+"worksheet+xml'/>";
                    book+="<sheet name='"+name+"' sheetId='"+id+"' r:id='r"+id+"'/>";
                    rels+="<Relationship Id='r"+id+"' Type='"+Relations+"/worksheet' Target='"+sheet+"'/>";
                    Part(zip,"xl/"+sheet,sheetXml(i));
                }
                Part(zip,"[Content_Types].xml",types+"</Types>");
                Part(zip,"_rels/.rels","<Relationships xmlns='"+Package+"'><Relationship Id='doc' Type='"+Relations+"/officeDocument' Target='xl/workbook.xml'/></Relationships>");
                Part(zip,"xl/_rels/workbook.xml.rels",rels+"</Relationships>");
                Part(zip,"xl/workbook.xml",book+"</sheets><calcPr calcId='191029' fullCalcOnLoad='1'/></workbook>");
                Part(zip,"xl/styles.xml",Styles);
            }
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static string Sheet(ProjectReport report,int index){
        bool detail=index==3;
        var cols=detail?new[]{17,17,32,42,40,16,18}:new[]{17,32,42,16,17,18};
        var headers=detail?new[]{"Work date","Project ID","Client","Project","Task","Hours","Timer"}:new[]{"Project ID","Client","Project","Entries","Hours","Time (h:mm:ss)"};
        string end=detail?"G":"F";
        var xml=new StringBuilder("<worksheet xmlns='"+Schema+"'><sheetViews><sheetView workbookViewId='0' showGridLines='0'><pane ySplit='4' topLeftCell='A5' activePane='bottomLeft' state='frozen'/></sheetView></sheetViews><cols>");
        for(int i=0;i<cols.Length;i++)xml.Append("<col min='"+(i+1)+"' max='"+(i+1)+"' width='"+cols[i]+"' customWidth='1'/>");
        xml.Append("</cols><sheetData>");
        xml.Append(Row(1,Text("A1",detail?"Time entries":report.Names[index]+" project hours",1),32));
        xml.Append(Row(2,Text("A2",report.Source,2)));
        xml.Append(detail?Row(3,Text("A3","All entries used by the three summaries · "+report.From+" to "+report.To,2)):
            Row(3,Text("A3","From",2)+Num("B3",report.Starts[index].ToOADate(),4)+Text("C3","Through",2)+Num("D3",report.Ends[index].ToOADate(),4)));
        xml.Append(Row(4,String.Concat(headers.Select((h,i)=>Text(((char)('A'+i))+"4",h,3))),24));
        int r=5;
        if(detail){
            foreach(var line in report.Lines){
                xml.Append(Row(r,Num("A"+r,line.Day.ToOADate(),4)+Num("B"+r,line.Id)+Text("C"+r,line.Client)+Text("D"+r,line.Project)+Text("E"+r,line.Task)+Num("F"+r,line.Hours,5)+Text("G"+r,line.Live?"Running":"Stopped")));r++;
            }
        }else{
            int last=report.Lines.Count+4;
            var rows=report.Totals(index);
            foreach(var line in rows){
                string dates="Entries!$A$5:$A$"+last;
                string tests="Entries!$B$5:$B$"+last+",$A"+r+","+dates+",\">=\"&$B$3,"+dates+",\"<=\"&$D$3";
                xml.Append(Row(r,Num("A"+r,line.Id)+Text("B"+r,line.Client)+Text("C"+r,line.Project)
                    +Num("D"+r,line.Count,0,"COUNTIFS("+tests+")")
                    +Num("E"+r,line.Hours,5,"SUMIFS(Entries!$F$5:$F$"+last+","+tests+")")
                    +Num("F"+r,line.Hours/24,6,"E"+r+"/24")));r++;
            }
            double hours=rows.Sum(x=>x.Hours);
            xml.Append(Row(r,Text("A"+r,"Total",7)+Text("B"+r,"",7)+Text("C"+r,"",7)
                +Num("D"+r,rows.Sum(x=>x.Count),7,r==5?"0":"SUM(D5:D"+(r-1)+")")
                +Num("E"+r,hours,8,r==5?"0":"SUM(E5:E"+(r-1)+")")
                +Num("F"+r,hours/24,9,"E"+r+"/24"),25));
        }
        xml.Append("</sheetData>");
        if(r>5)xml.Append("<autoFilter ref='A4:"+end+(r-1)+"'/>");
        xml.Append("<mergeCells count='"+(detail?3:2)+"'><mergeCell ref='A1:"+end+"1'/><mergeCell ref='A2:"+end+"2'/>"+(detail?"<mergeCell ref='A3:G3'/>":"")+"</mergeCells>");
        return xml.Append("<pageSetup orientation='landscape' fitToWidth='1' fitToHeight='0'/></worksheet>").ToString();
    }
    const string Styles=@"<styleSheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'>
<numFmts count='2'><numFmt numFmtId='164' formatCode='yyyy-mm-dd'/><numFmt numFmtId='165' formatCode='[h]:mm:ss'/></numFmts>
<fonts count='4'>
<font><sz val='11'/><color rgb='FF222329'/><name val='Calibri'/></font>
<font><b/><sz val='17'/><color rgb='FFFFFFFF'/><name val='Calibri'/></font>
<font><sz val='10'/><color rgb='FF53545A'/><name val='Calibri'/></font>
<font><b/><sz val='11'/><color rgb='FF151518'/><name val='Calibri'/></font>
</fonts>
<fills count='5'><fill><patternFill patternType='none'/></fill><fill><patternFill patternType='gray125'/></fill>
<fill><patternFill patternType='solid'><fgColor rgb='FF151518'/></patternFill></fill>
<fill><patternFill patternType='solid'><fgColor rgb='FFFF7900'/></patternFill></fill>
<fill><patternFill patternType='solid'><fgColor rgb='FFFFE9D4'/></patternFill></fill></fills>
<borders count='1'><border><left/><right/><top/><bottom/><diagonal/></border></borders>
<cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs>
<cellXfs count='10'>
<xf xfId='0' fontId='0' fillId='0' borderId='0' numFmtId='0'/>
<xf xfId='0' fontId='1' fillId='2' borderId='0' numFmtId='0' applyFill='1' applyFont='1'/>
<xf xfId='0' fontId='2' fillId='0' borderId='0' numFmtId='0' applyFont='1'/>
<xf xfId='0' fontId='3' fillId='3' borderId='0' numFmtId='0' applyFill='1' applyFont='1'/>
<xf xfId='0' fontId='0' fillId='0' borderId='0' numFmtId='164' applyNumberFormat='1'/>
<xf xfId='0' fontId='0' fillId='0' borderId='0' numFmtId='2' applyNumberFormat='1'/>
<xf xfId='0' fontId='0' fillId='0' borderId='0' numFmtId='165' applyNumberFormat='1'/>
<xf xfId='0' fontId='3' fillId='4' borderId='0' numFmtId='0' applyFill='1' applyFont='1'/>
<xf xfId='0' fontId='3' fillId='4' borderId='0' numFmtId='2' applyFill='1' applyFont='1' applyNumberFormat='1'/>
<xf xfId='0' fontId='3' fillId='4' borderId='0' numFmtId='165' applyFill='1' applyFont='1' applyNumberFormat='1'/>
</cellXfs><cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles></styleSheet>";
}
