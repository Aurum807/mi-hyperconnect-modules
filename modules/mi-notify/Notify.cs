using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Threading;

class Notice {
    public string Key, Group, App, Title, Body, Mid, Source;
    public long Time, Expires; public bool Removed;
    public bool Verified;
}
class Inbox {
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=12};
    readonly Dictionary<string,Notice> items=new Dictionary<string,Notice>();
    readonly Dictionary<string,string> seen=new Dictionary<string,string>();
    readonly Queue<string> order=new Queue<string>(), mids=new Queue<string>();
    static string Field(Dictionary<string,object> p,string name,int max,bool required=false) {
        object v;
        string s=p.TryGetValue(name,out v) && v!=null ? Convert.ToString(v) : "";
        if(s.Length>max || (required && String.IsNullOrWhiteSpace(s)) || s.Contains("\0")) throw new FormatException();
        return s;
    }
    static string Id(params string[] parts) {
        // Versioned local identifiers only. Never used to authenticate a device.
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(String.Join("\0",parts))),0,16).Replace("-","");
    }
    static long Now() {return (DateTime.UtcNow.Ticks-621355968000000000L)/10000;}
    static void Remove(Notice n) {
        n.Title=n.Body="";
        n.Removed=true;n.Verified=false;n.Expires=0;
    }
    public IEnumerable<Notice> Expire() {
        long now=Now();
        foreach(var n in items.Values)if(n.Expires>0 && now>=n.Expires){
            Remove(n); yield return n;
        }
    }
    public string Accept(string line,bool trustedLocal,out Notice n) {
        n=null;
        var rpc=json.Deserialize<Dictionary<string,object>>(line);
        string method=Field(rpc,"method",64,true);
        bool cancel=method=="notif.remove";
        if(!cancel && method!="notif.forward")throw new FormatException();
        var p=(Dictionary<string,object>)rpc["params"];
        string transport=Field(rpc,"transportChannel",20,true);
        if(transport!="mitalk" && transport!="continuity")throw new FormatException();
        bool verified=trustedLocal && transport=="continuity";
        string device=Field(p,"sourceDeviceId",128,true),app=Field(p,"packageName",200,true);
        string mid=Field(rpc,"mid",128,true),tag=Field(p,"notificationTag",160);
        string id=Field(p,"notificationId",80);
        string key=id==""?Id(device,app,"key",Field(p,"notificationKey",256,true)):Id(device,app,"id",tag,id);
        string token=Id(device,app,method,mid);
        long when;
        if(!long.TryParse(Field(p,"postTime",24,true),out when)||when<0)throw new FormatException();
        long expires=0;
        if(p.ContainsKey("expiresAt") && !cancel) {
            if(!long.TryParse(Field(p,"expiresAt",24,true),out expires) || expires<=when)throw new FormatException();
            if(expires<=Now())return "expired";
        }
        string title=Field(p,"title",512),body=Field(p,"content",8192);
        if(Field(p,"verifyCode",64)!="") { title="验证码通知";body="请在手机上查看"; }
        Notice old;
        items.TryGetValue(key,out old);
        if(old!=null && (when<old.Time || (old.Removed && when<=old.Time)))return "stale";
        if(old!=null && old.Verified && !verified && cancel)return "unverified";
        if(seen.ContainsKey(token)){
            if(!cancel && old!=null && !old.Removed && old.Mid==mid && seen[token]==key && verified && !old.Verified) {
                // Replace with the local payload; do not confer trust on cloud content.
                old.Title=title;old.Body=body;old.Verified=true;old.Time=when;old.Expires=expires;n=old;
                return "upgrade";
            }
            return "duplicate";
        }
        if(old!=null && (old.Time>when || (old.Time==when && old.Verified && !verified)))return "stale";
        seen[token]=key;mids.Enqueue(token);
        if(mids.Count>1024)seen.Remove(mids.Dequeue());
        if(old==null)order.Enqueue(key);
        if(order.Count>128)items.Remove(order.Dequeue());
        n=new Notice{Key=key,Group=Id(device,app),Source=device,App=app,Title=title,Body=body,Time=when,Expires=expires,Mid=mid,Verified=verified};
        items[key]=n;
        if(cancel){Remove(n);return "remove";}
        return old==null || old.Removed?"show":"update";
    }
}
class Notify {
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    static readonly Dictionary<string,Form> cards=new Dictionary<string,Form>();
    static void CloseCard(Notice n){
        Form f;
        if(cards.TryGetValue(n.Group,out f) && ((Notice)f.Controls[0].Tag).Key==n.Key)f.Close();
    }
    static void Card(Notice n) {
        Form f;
        if(!cards.TryGetValue(n.Group,out f)){
            if(cards.Count>=3) new List<Form>(cards.Values)[0].Close();
            f=new Form{Text="RS · 手机通知",ShowInTaskbar=false,TopMost=true,StartPosition=FormStartPosition.Manual,FormBorderStyle=FormBorderStyle.FixedToolWindow,ClientSize=new Size(354,128),BackColor=Color.White,Font=new Font("Microsoft YaHei UI",10)};
            var text=new Label{Dock=DockStyle.Fill,Padding=new Padding(14,10,14,4),AutoEllipsis=true,UseMnemonic=false};
            f.Controls.Add(text);
            var timer=new System.Windows.Forms.Timer{Interval=8000};
            timer.Tick+=delegate{f.Close();};
            f.FormClosed+=delegate{timer.Dispose();cards.Remove(n.Group);};
            f.Tag=timer;
            text.Click+=delegate{
                var current=(Notice)text.Tag;
                if(current.Verified)Console.WriteLine(json.Serialize(new {action="request-mirror",key=current.Key}));
                f.Close();
            };
            cards[n.Group]=f;
        }
        f.Controls[0].Tag=n;
        f.Controls[0].Text=n.App+"  ·  "+(n.Verified?"局域网已核验":"手机通知 · 仅展示")+"\n"+n.Title+"\n"+n.Body;
        var area=Screen.PrimaryScreen.WorkingArea;
        int y=area.Bottom-14;
        foreach(var c in cards.Values){y-=c.Height+8;c.Location=new Point(area.Right-c.Width-16,y);}
        if(!f.Visible)f.Show();
        var t=(System.Windows.Forms.Timer)f.Tag;t.Stop();t.Start();
    }
    [STAThread] static int Main(string[] args) {
        Console.InputEncoding=new UTF8Encoding(false);Console.OutputEncoding=new UTF8Encoding(false);
        var inbox=new Inbox();
        // No untrusted input field may set trustedLocal; reserved for a future RS adapter.
        if(args.Length!=1 || args[0]!="--cards")return 2;
        bool ui=true;
        Application.EnableVisualStyles();
        var lines=new System.Collections.Concurrent.BlockingCollection<string>(32);
        var input=new Thread(delegate(){
            try{
                var buffer=new StringBuilder();bool tooLong=false;int ch;
                while((ch=Console.In.Read())>=0){
                    if(ch=='\n'){lines.Add(tooLong?"":buffer.ToString());buffer.Clear();tooLong=false;}
                    else if(!tooLong){if(buffer.Length>=65536)tooLong=true;else buffer.Append((char)ch);}
                }
                if(tooLong || buffer.Length>0)lines.Add(tooLong?"":buffer.ToString());
            }
            finally{lines.CompleteAdding();}
        });input.IsBackground=true;input.Start();
        while(!lines.IsCompleted){
            foreach(var expired in inbox.Expire()){
                if(ui)CloseCard(expired);
                Console.WriteLine(json.Serialize(new{action="expire",key=expired.Key,group=expired.Group}));
            }
            string line;
            if(lines.TryTake(out line,25)){
                try {
                    Notice n;var action=inbox.Accept(line,false,out n);
                    Console.WriteLine(json.Serialize(new{action=action,key=n==null?null:n.Key,group=n==null?null:n.Group}));
                    if(ui && n!=null){if(n.Removed)CloseCard(n);else Card(n);}
                }catch(Exception){Console.WriteLine("{\"action\":\"invalid\"}");}
            }
            if(ui)Application.DoEvents();
            if(lines.IsCompleted && cards.Count>0)Thread.Sleep(25);
        }
        return 0;
    }
}
