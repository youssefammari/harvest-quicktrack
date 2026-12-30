using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// Small bilingual vocabulary for time-entry shorthand. Unknown phrases stay in the user's language.
static class InlineWriter {
    sealed class Phrase {
        public string En,Fr;
        public Regex Prefix;
        public List<HashSet<string>> Examples;
        public Phrase(string en,string fr,params string[] aliases){
            En=en;Fr=fr;
            var choices=aliases.Concat(new[]{en,fr}).Distinct().OrderByDescending(s=>s.Length).ToList();
            Examples=choices.Where(t=>t.Contains(" ")).Select(Features).ToList();
            Prefix=new Regex(@"^(?:"+String.Join("|",choices.Select(Regex.Escape))+@")(?=$|[\s:–—-])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }
    }
    static readonly Phrase[] vocabulary={
        new Phrase("Weekly check-in","Point hebdomadaire","weekly sync","weekly mtg","weekly meeting","point hebdo","réunion hebdo","weekly check in"),
        new Phrase("Daily check-in","Point quotidien","daily sync","daily stand-up","daily standup","daily meeting","daily scrum","point quotidien"),
        new Phrase("Project kickoff","Réunion de lancement","kickoff","kick-off","kick off","project kick-off"),
        new Phrase("Follow-up meeting","Réunion de suivi","follow up meeting","follow-up call","suivi projet"),
        new Phrase("Project status update","Point d’avancement","status update","status mtg","status meeting","project update","point d'avancement"),
        new Phrase("Team meeting","Réunion d’équipe","team sync","team mtg","réunion d'équipe","réunion équipe"),
        new Phrase("Client meeting","Réunion client","client call","client mtg","rdv client","customer meeting"),
        new Phrase("Sprint planning","Planification du sprint","sprint plan","planning sprint"),
        new Phrase("Sprint retrospective","Rétrospective du sprint","sprint retro","rétro sprint"),
        new Phrase("Architecture review","Revue d’architecture","arch review","revue d'architecture"),
        new Phrase("Access review","Revue des accès","access rights review","revue accès"),
        new Phrase("Security review","Revue de sécurité","sec review","revue sécurité"),
        new Phrase("Incident follow-up","Suivi d’incident","incident follow up","suivi incident"),
        new Phrase("Incident analysis","Analyse d’incident","incident investigation","analyse incident"),
        new Phrase("Troubleshooting","Diagnostic","troubleshoot","troubleshooting"),
        new Phrase("Documentation","Documentation","docs","doc","documentation"),
        new Phrase("Code review","Revue de code","pr review","review PR","revue de PR"),
        new Phrase("Deployment","Déploiement","deploy","deploiement"),
        new Phrase("Configuration","Configuration","config","cfg"),
        new Phrase("Testing","Tests","testing","tests"),
        new Phrase("Meeting","Réunion","mtg","reunion","réu"),
        new Phrase("Workshop","Atelier","workshop")
    };
    // Nearest-neighbor classification of short labels with reordered words or typos.
    // Leave identifiers, ambiguous matches and free-form details untouched.
    static HashSet<string> Features(string label){
        var set=new HashSet<string>();
        foreach(var word in Regex.Split(label.ToLowerInvariant(),@"[^\p{L}]+").Where(w=>w!="")){
            set.Add("="+word);
            string padded="^"+word+"$";
            for(int i=0;i<padded.Length-1;i++)set.Add(padded.Substring(i,2));
        }
        return set;
    }
    static Phrase Classify(string label){
        if(label.Length>48 || label.Length<8 || !Regex.IsMatch(label,@"^\p{L}+(?: \p{L}+){1,3}$"))return null;
        var input=Features(label);
        double best=0,runnerUp=0;
        Phrase chosen=null;
        foreach(var phrase in vocabulary){
            double score=0;
            foreach(var example in phrase.Examples){
                if(example.Count(f=>f.StartsWith("="))!=label.Count(c=>c==' ')+1)continue;
                double similarity=example.Count(input.Contains)/Math.Sqrt(example.Count*input.Count);
                score=Math.Max(score,similarity);
            }
            if(score>best){runnerUp=best;best=score;chosen=phrase;}
            else runnerUp=Math.Max(runnerUp,score);
        }
        return best>=.79 && best-runnerUp>=.09?chosen:null;
    }
    static string Clean(string text){
        return Regex.Replace(text??"",@"\s+"," ").Trim();
    }
    static string Capitalize(string text){
        if(text.Length==0 || Regex.IsMatch(text,@"^\S*(?:[/@\\]|[a-z][A-Z])"))return text;
        return Char.ToUpperInvariant(text[0])+text.Substring(1);
    }
    static string End(string text){
        return Regex.IsMatch(text,@"[.!?…]$")?text:text+".";
    }
    static string Expand(string text,bool fr,bool meeting){
        text=Regex.Replace(text,@"^(?:(?:re|fw|fwd|tr)\s*:\s*|\[(?:external|externe)\]\s*)+","",RegexOptions.IgnoreCase);
        if(text=="")return "";
        var parts=Regex.Split(text,@"\s+[–—-]\s+|:\s+");
        var prediction=Classify(parts[0]);
        if(prediction!=null)return (fr?prediction.Fr:prediction.En)+(parts.Length==1?"":" — "+String.Join(" — ",parts.Skip(1)));
        foreach(var phrase in vocabulary){
            var match=phrase.Prefix.Match(text);
            if(!match.Success)continue;
            string tail=text.Substring(match.Length).TrimStart(' ',':','–','—','-');
            return (fr?phrase.Fr:phrase.En)+(tail==""?"":" — "+tail);
        }
        if(meeting && !Regex.IsMatch(text,@"\b(meeting|réunion|call|sync|workshop|atelier|standup)\b",RegexOptions.IgnoreCase))
            return (fr?"Réunion":"Meeting")+" — "+text;
        return Capitalize(text);
    }
    public static string Write(Pick pick,bool meeting,string notes,string points,int style,int language){
        bool fr=language==1;
        var lines=Regex.Split((notes??"")+"\n"+(points??""),@"[\r\n•]+|;\s+")
            .Select(t=>Clean(Regex.Replace(t,@"^\s*[-*]\s+",""))).Where(t=>t.Length>0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if(lines.Count==0)return "";
        string topic=Expand(lines[0],fr,meeting);
        if(topic=="")return "";
        if(style==1)return topic;
        if(style==2 && pick!=null && !String.IsNullOrWhiteSpace(pick.T.name) &&
            topic.IndexOf(pick.T.name,StringComparison.OrdinalIgnoreCase)<0)
            topic=pick.T.name+" · "+topic;
        var body=new List<string>{End(topic)};
        foreach(var item in lines.Skip(1)){
            string detail=Capitalize(item);
            if(style==3){
                detail=Regex.Replace(detail,@"\bETA\b",fr?"date estimée":"estimated date");
                detail=Regex.Replace(detail,@"\bUAT\b",fr?"tests d’acceptation":"user acceptance testing");
                detail=Regex.Replace(detail,@"\bMFA\b",fr?"authentification multifacteur":"multi-factor authentication");
            }
            body.Add(End(detail));
        }
        var result=String.Join(" ",body);
        if(result.Length>5000)return "";
        return result;
    }
}
