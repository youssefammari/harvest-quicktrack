using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

static class MeetingExport {
    internal static void RequireApproval(MeetingReport report,MeetingJob job){
        if(!MeetingFiles.Approved(report)||report.TranscriptVersion!=job.TranscriptVersion)throw new Problem("Review the current transcript/report and approve this report before exporting.");
        if(String.IsNullOrEmpty(report.TranscriptHash)||report.TranscriptHash!=MeetingFiles.Hash(MeetingFiles.CorrectedPath(job,job.TranscriptVersion)))throw new Problem("The supporting transcript changed. Generate and approve a new report.");
        if(report.ReviewMethod!="Whole report"&&report.Facts.Any(f=>f.Review!="Accepted"&&f.Review!="Rejected"))throw new Problem("Review the report on the recording page, or accept/reject the individual facts in the advanced view.");
    }
    internal static void Save(string path,MeetingReport report,MeetingJob job,bool appendix){
        RequireApproval(report,job);string text=report.Text+(appendix?MeetingIntelligence.EvidenceAppendix(report):"");string ext=Path.GetExtension(path).ToLowerInvariant(),temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            if(ext==".docx")Docx(temp,text);else if(ext==".pdf")Pdf(temp,text);else if(ext==".json")File.WriteAllText(temp,MeetingFiles.Json.Serialize(new{report.JobId,report.Language,report.DocumentType,report.Title,report.State,report.Text,report.Version,report.TranscriptVersion,report.ApprovedAt,report.ReviewMethod,OriginalEvidenceIncluded=appendix,Facts=report.Facts.Where(f=>report.ReviewMethod=="Whole report"?f.Review!="Rejected":f.Review=="Accepted").Select(f=>new{f.Id,f.Category,f.Description,f.Status,f.Owner,f.Deadline,f.Review,Evidence=f.Evidence.Select(e=>new{e.SegmentId,e.SourceType,e.Start,e.End,Quote=appendix?e.Quote:null})})}),MeetingFiles.Utf8);
            else if(ext==".txt"||ext==".md")File.WriteAllText(temp,text,MeetingFiles.Utf8);else throw new Problem("Choose DOCX, PDF, Markdown, TXT or JSON.");
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void Part(ZipArchive zip,string name,string xml){using(var stream=zip.CreateEntry(name,CompressionLevel.Optimal).Open())using(var writer=new StreamWriter(stream,MeetingFiles.Utf8))writer.Write(xml);}
    internal static void Docx(string path,string text){
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)){
            Part(zip,"[Content_Types].xml","<?xml version=\"1.0\" encoding=\"utf-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
            Part(zip,"_rels/.rels","<?xml version=\"1.0\" encoding=\"utf-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            var settings=new XmlWriterSettings{Encoding=MeetingFiles.Utf8,CloseOutput=true};using(var writer=XmlWriter.Create(zip.CreateEntry("word/document.xml").Open(),settings)){
                const string ns="http://schemas.openxmlformats.org/wordprocessingml/2006/main";writer.WriteStartDocument();writer.WriteStartElement("w","document",ns);writer.WriteStartElement("w","body",ns);
                foreach(string line in text.Replace("\r","").Split('\n')){
                    writer.WriteStartElement("w","p",ns);writer.WriteStartElement("w","r",ns);
                    if(line.StartsWith("#")){writer.WriteStartElement("w","rPr",ns);writer.WriteElementString("w","b",ns,"");writer.WriteEndElement();}
                    writer.WriteStartElement("w","t",ns);writer.WriteAttributeString("xml","space",null,"preserve");writer.WriteString(line.TrimStart('#',' '));writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();
                }
                writer.WriteStartElement("w","sectPr",ns);writer.WriteStartElement("w","pgSz",ns);writer.WriteAttributeString("w","w",ns,"11906");writer.WriteAttributeString("w","h",ns,"16838");writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndDocument();
            }
        }
    }
    // Raster pages preserve French, English and original Arabic quotations without installing a PDF service.
    // The PDF is suitable for viewing/printing; use DOCX/TXT for selectable, editable text.
    internal static void Pdf(string path,string text){
        var pages=new List<byte[]>();const int width=1190,height=1684,margin=90;int y=margin;
        Bitmap page=null;Graphics graphics=null;var font=new Font("Segoe UI",22,GraphicsUnit.Pixel);
        Action begin=()=>{page=new Bitmap(width,height);page.SetResolution(144,144);graphics=Graphics.FromImage(page);graphics.Clear(Color.White);graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;y=margin;};
        Action finish=()=>{using(var memory=new MemoryStream()){var codec=ImageCodecInfo.GetImageEncoders().First(c=>c.MimeType=="image/jpeg");using(var parameters=new EncoderParameters(1)){parameters.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,88L);page.Save(memory,codec,parameters);}pages.Add(memory.ToArray());}graphics.Dispose();page.Dispose();graphics=null;page=null;};
        try{
            begin();
            foreach(string paragraph in text.Replace("\r","").Split('\n')){
                string remaining=paragraph;do{
                    int length=Math.Min(110,remaining.Length);while(length>1&&graphics.MeasureString(remaining.Substring(0,length),font).Width>width-margin*2)length--;
                    if(length<remaining.Length){int at=remaining.LastIndexOf(' ',Math.Max(0,length-1),length);if(at>length/2)length=at;}
                    string line=remaining.Substring(0,length);remaining=remaining.Substring(length).TrimStart();
                    if(y+36>height-margin){finish();if(pages.Count>1000)throw new Problem("The PDF exceeds the page limit. Export DOCX or text instead.");begin();}
                    bool arabic=System.Text.RegularExpressions.Regex.IsMatch(line,@"[\u0600-\u06ff]");using(var format=new StringFormat()){if(arabic)format.FormatFlags|=StringFormatFlags.DirectionRightToLeft;graphics.DrawString(line,font,Brushes.Black,new RectangleF(margin,y,width-margin*2,38),format);}y+=34;
                }while(remaining.Length>0);
            }finish();
        }finally{if(graphics!=null)graphics.Dispose();if(page!=null)page.Dispose();font.Dispose();}
        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
            var offsets=new List<long>{0};Action<string> write=s=>{byte[] bytes=Encoding.ASCII.GetBytes(s);output.Write(bytes,0,bytes.Length);};
            Action<int,string> obj=(id,body)=>{while(offsets.Count<=id)offsets.Add(0);offsets[id]=output.Position;write(id+" 0 obj\n"+body+"\nendobj\n");};
            write("%PDF-1.4\n");obj(1,"<< /Type /Catalog /Pages 2 0 R >>");obj(2,"<< /Type /Pages /Count "+pages.Count+" /Kids ["+String.Join(" ",Enumerable.Range(0,pages.Count).Select(i=>(3+i*3)+" 0 R"))+"] >>");
            for(int i=0;i<pages.Count;i++){
                int id=3+i*3;obj(id,"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /Im0 "+(id+1)+" 0 R >> >> /Contents "+(id+2)+" 0 R >>");
                while(offsets.Count<=id+1)offsets.Add(0);offsets[id+1]=output.Position;write((id+1)+" 0 obj\n<< /Type /XObject /Subtype /Image /Width "+width+" /Height "+height+" /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length "+pages[i].Length+" >>\nstream\n");output.Write(pages[i],0,pages[i].Length);write("\nendstream\nendobj\n");
                string content="q 595 0 0 842 0 0 cm /Im0 Do Q\n";obj(id+2,"<< /Length "+Encoding.ASCII.GetByteCount(content)+" >>\nstream\n"+content+"endstream");
            }
            long cross=output.Position;write("xref\n0 "+offsets.Count+"\n0000000000 65535 f \n");foreach(long offset in offsets.Skip(1))write(offset.ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");write("trailer\n<< /Size "+offsets.Count+" /Root 1 0 R >>\nstartxref\n"+cross+"\n%%EOF\n");
        }
    }
    internal static void OutlookDraft(MeetingReport report,MeetingJob job,bool appendix){
        RequireApproval(report,job);object outlook=null,mail=null;
        try{
            var type=Type.GetTypeFromProgID("Outlook.Application");if(type==null)throw new Problem("Classic Outlook is required to open an email draft.");outlook=Activator.CreateInstance(type);mail=type.InvokeMember("CreateItem",BindingFlags.InvokeMethod,null,outlook,new object[]{0});
            var t=mail.GetType();t.InvokeMember("Subject",BindingFlags.SetProperty,null,mail,new object[]{report.Title??"Meeting report"});t.InvokeMember("Body",BindingFlags.SetProperty,null,mail,new object[]{report.Text+(appendix?MeetingIntelligence.EvidenceAppendix(report):"")});t.InvokeMember("Display",BindingFlags.InvokeMethod,null,mail,new object[]{false});
        }finally{if(mail!=null&&Marshal.IsComObject(mail))Marshal.ReleaseComObject(mail);if(outlook!=null&&Marshal.IsComObject(outlook))Marshal.ReleaseComObject(outlook);}
    }
}
