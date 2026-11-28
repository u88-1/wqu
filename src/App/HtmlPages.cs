using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeminiMenu;

public static class HtmlPages
{
    static string E(string s) => WebUtility.HtmlEncode(s);

    // ------------------------------------------------------------------ bodies

    static readonly Regex Speaker = new(@"^(\s*(?:\[\d{1,3}:\d{2}(?::\d{2})?\]\s*)?(?:דובר|Speaker)\s*\d+\s*:)(.*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string TranscriptBody(string text)
    {
        var sb = new StringBuilder();
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) continue;
            var m = Speaker.Match(line);
            if (m.Success) sb.Append("<p dir=\"auto\"><strong>").Append(E(m.Groups[1].Value)).Append("</strong>").Append(E(m.Groups[2].Value)).AppendLine("</p>");
            else sb.Append("<p dir=\"auto\">").Append(E(line)).AppendLine("</p>");
        }
        return sb.ToString();
    }

    /// <summary>Book-style text: headings ("# ", "## ") become headings, [?] / [לא ברור] markers are highlighted, and the review list follows.</summary>
    public static string BookBody(string text, List<string>? flags = null)
    {
        var sb = new StringBuilder();
        foreach (var raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (BookStyle.IsHeading(line, out var level, out var title))
            {
                var tag = level == 1 ? "h2" : "h3";
                sb.Append('<').Append(tag).Append(" dir=\"auto\">").Append(E(title)).Append("</").Append(tag).AppendLine(">");
                continue;
            }
            sb.Append("<p dir=\"auto\">");
            int pos = 0;
            foreach (System.Text.RegularExpressions.Match m in BookStyle.FlagRegex.Matches(line))
            {
                sb.Append(E(line[pos..m.Index])).Append("<mark>").Append(E(m.Value)).Append("</mark>");
                pos = m.Index + m.Length;
            }
            sb.Append(E(line[pos..])).AppendLine("</p>");
        }
        if (flags is { Count: > 0 })
        {
            sb.AppendLine("<section class=\"review\"><h2>מקומות לבירור</h2><ul>");
            foreach (var f in flags) sb.AppendLine("<li dir=\"auto\">" + E(f) + "</li>");
            sb.AppendLine("</ul></section>");
        }
        return sb.ToString();
    }

    public static string SummaryBody(SummaryData d)
    {
        var sb = new StringBuilder();
        if (d.OneLine.Length > 0)
            sb.AppendLine("<section class=\"one\"><h2>על מה המקור</h2><p dir=\"auto\">" + E(d.OneLine) + "</p></section>");
        void List(string title, List<string> items)
        {
            if (items.Count == 0) return;
            sb.AppendLine("<section><h2>" + E(title) + "</h2><ul>");
            foreach (var i in items) sb.AppendLine("<li dir=\"auto\">" + E(i) + "</li>");
            sb.AppendLine("</ul></section>");
        }
        List("הנקודות העיקריות", d.MainPoints);
        List("נושאים", d.Topics);
        List("משתתפים", d.Participants);
        List("החלטות", d.Decisions);
        List("בעיות", d.Problems);
        List("מידע חסר ושאלות פתוחות", d.Missing);
        List("המלצות", d.Recommendations);
        List("פעולות שיש לבצע", d.Actions);
        List("תאריכים ומועדים", d.Dates);
        List("סכומים", d.Amounts);
        return sb.ToString();
    }

    public static string TranscriptSummaryBody(string transcript, SummaryData summary) =>
        "<section><h2>תמלול</h2>" + TranscriptBody(transcript) + "</section>" +
        "<section><h2>סיכום</h2>" + SummaryBody(summary) + "</section>";

    // ------------------------------------------------------------------ page shell

    const string Css = @"
:root{--bg:#f3f5f9;--card:#fff;--text:#1d2433;--muted:#667085;--accent:#2563eb;--accent-d:#1d4ed8;--line:#e4e8f0;--err:#b42318;--errbg:#fef3f2}
@media (prefers-color-scheme:dark){:root{--bg:#10141c;--card:#1a2030;--text:#e8ecf4;--muted:#9aa4b8;--accent:#5b8cff;--accent-d:#7aa2ff;--line:#2a3347;--err:#ff8a7a;--errbg:#2a1a1a}}
*{box-sizing:border-box}
body{margin:0;background:var(--bg);color:var(--text);font-family:'Segoe UI','Noto Sans Hebrew',Arial,sans-serif;line-height:1.75;font-size:18px}
.wrap{max-width:860px;margin:0 auto;padding:24px 16px 60px}
header{display:flex;gap:16px;align-items:flex-start;justify-content:space-between;flex-wrap:wrap;margin-bottom:16px}
h1{font-size:1.45rem;margin:0 0 4px;line-height:1.35}
.meta{color:var(--muted);font-size:.9rem;word-break:break-all}
button#copy{background:var(--accent);color:#fff;border:0;border-radius:10px;padding:10px 22px;font-size:1rem;font-family:inherit;cursor:pointer;font-weight:600;box-shadow:0 1px 3px rgba(0,0,0,.2)}
button#copy:hover{background:var(--accent-d)}
button#copy.done{background:#16a34a}
.card{background:var(--card);border:1px solid var(--line);border-radius:14px;padding:22px 28px;box-shadow:0 1px 4px rgba(0,0,0,.06)}
.card p{margin:.2em 0 .9em}
section{margin-bottom:1.4rem}
section:last-child{margin-bottom:0}
h2{font-size:1.1rem;color:var(--accent);margin:0 0 .35rem}
.card>h2{margin-top:1.2rem}
.card>h3{font-size:1rem;margin:1rem 0 .3rem}
mark{background:#fff3b0;color:#1d2433;padding:0 3px;border-radius:4px}
.review{border-top:1px solid var(--line);padding-top:1rem;margin-top:1.4rem}
.one p{font-size:1.15rem;font-weight:600}
ul{margin:.2rem 0;padding-inline-start:1.4rem}
li{margin-bottom:.4rem}
.note{background:#fff7e0;color:#6b4a00;border:1px solid #f0d58a;border-radius:10px;padding:10px 14px;margin-bottom:14px;font-size:.95rem}
footer{color:var(--muted);font-size:.8rem;margin-top:14px;text-align:center}
.err{border-color:var(--err);background:var(--errbg)}
.err h2{color:var(--err)}
details{margin-top:1rem;color:var(--muted);font-size:.85rem}
pre{white-space:pre-wrap;direction:ltr;text-align:left;background:rgba(0,0,0,.06);padding:10px;border-radius:8px;overflow:auto}
code{direction:ltr;unicode-bidi:embed;background:rgba(0,0,0,.07);padding:1px 6px;border-radius:5px;font-size:.9em}
a{color:var(--accent)}
.tabs{display:flex;gap:6px;margin:0 0 10px}
.tabs button,.regen button{background:var(--card);color:var(--text);border:1px solid var(--line);border-radius:10px;padding:8px 18px;font-size:.95rem;font-family:inherit;cursor:pointer}
.tabs button.on{background:var(--accent);color:#fff;border-color:var(--accent);font-weight:600}
.regen{display:none;align-items:center;gap:10px;flex-wrap:wrap;margin:0 0 10px;font-size:.95rem}
.regen select{font-family:inherit;font-size:.95rem;padding:6px 8px;border-radius:8px;border:1px solid var(--line);background:var(--card);color:var(--text)}
.regen button:disabled,.regen select:disabled{opacity:.5;cursor:default}
.book{font-family:'Frank Ruhl Libre','David Libre','David','Times New Roman',serif;font-size:1.2rem;line-height:1.95;text-align:justify;text-justify:inter-word;hyphens:manual}
.book p{margin:0 0 1em}
.book h2,.book h3{text-align:right;font-family:inherit}
@media print{button#copy,.tabs,.regen,footer{display:none}body{background:#fff}.card{box-shadow:none}}";

    const string CopyScript = @"
const btn=document.getElementById('copy');
const cur=function(){return typeof TABPLAIN==='function'?TABPLAIN():PLAIN};
function fallback(t){const a=document.createElement('textarea');a.value=t;a.style.position='fixed';a.style.opacity='0';document.body.appendChild(a);a.select();let ok=false;try{ok=document.execCommand('copy')}catch(e){}a.remove();return ok}
btn.addEventListener('click',async()=>{
  let ok=false;
  try{await navigator.clipboard.writeText(cur());ok=true}catch(e){ok=fallback(cur())}
  const old=btn.textContent;btn.textContent=ok?'הועתק ✓':'ההעתקה נכשלה';btn.classList.toggle('done',ok);
  setTimeout(()=>{btn.textContent=old;btn.classList.remove('done')},2000);
});";

    // The two tabs of a book-style result (static page): the exact transcript first, the written text second.
    const string TabsScript = @"
(function(){var e=document.getElementById('exact'),c=document.getElementById('content'),te=document.getElementById('tab-exact'),tb=document.getElementById('tab-book'),w='book';
function set(x){w=x;e.style.display=x==='exact'?'block':'none';c.style.display=x==='exact'?'none':'block';te.className=x==='exact'?'on':'';tb.className=x==='exact'?'':'on'}
te.addEventListener('click',function(){set('exact')});tb.addEventListener('click',function(){set('book')});
window.TABPLAIN=function(){return w==='exact'?EXACT:PLAIN};set('book');})();";

    static string Shell(string title, string meta, string bodyHtml, string? plain, string? noteHtml, string cardClass = "", bool isSummary = false, string? exactHtml = null, string? exactPlain = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"he\" dir=\"rtl\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.AppendLine("<title>" + E(title) + "</title><style>" + Css + "</style></head><body><div class=\"wrap\">");
        sb.AppendLine("<header><div><h1>" + E(title) + "</h1><div class=\"meta\">" + E(meta) + "</div></div>");
        if (plain != null) sb.AppendLine("<button id=\"copy\" type=\"button\">העתק הכל</button>");
        sb.AppendLine("</header>");
        if (noteHtml != null) sb.AppendLine("<div class=\"note\">" + noteHtml + "</div>");
        bool tabbed = exactHtml != null && plain != null;
        if (tabbed)
        {
            sb.AppendLine("<div class=\"tabs\" id=\"tabs\"><button type=\"button\" id=\"tab-exact\">תמלול מדויק</button><button type=\"button\" id=\"tab-book\" class=\"on\">נוסח כתוב</button></div>");
            sb.AppendLine("<div class=\"card\" id=\"exact\" style=\"display:none\">" + exactHtml + "</div>");
        }
        sb.AppendLine("<div class=\"card " + cardClass + "\" id=\"content\">" + bodyHtml + "</div>");
        sb.AppendLine("<footer>הופק באמצעות Gemini. ייתכנו אי-דיוקים, ולכן כדאי לבדוק פרטים חשובים מול המקור." +
            (isSummary ? " זה סיכום של Gemini, לא ציטוט." : "") + "</footer></div>");
        if (plain != null)
        {
            // JsonSerializer escapes < > & so the text cannot break out of the script tag.
            var tabs = tabbed ? "const EXACT=" + JsonSerializer.Serialize(exactPlain ?? "") + ";" + TabsScript : "";
            sb.AppendLine("<script>const PLAIN=" + JsonSerializer.Serialize(plain) + ";" + tabs + CopyScript + "</script>");
        }
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    public static string ResultPage(JobResult r)
    {
        var title = r.Title ?? (r.Kind == JobKind.Transcribe ? "תמלול הקלטה" : "סיכום מסמך");
        var meta = r.FileName + "  ·  " + HebrewDate.Stamp(DateTime.Now, ShowHebrewDate);
        if (r.ProcessingTime is { } elapsed)
            meta += "  ·  זמן עיבוד: " + $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        return Shell(title, meta, r.BodyHtml, r.PlainText, r.Note == null ? null : E(r.Note),
            cardClass: r.Title == "טקסט בסגנון ספר" ? "book" : "", isSummary: r.IsSummary,
            exactHtml: r.ExactBodyHtml, exactPlain: r.ExactPlainText);
    }

    // ------------------------------------------------------------------ live page

    const string LiveCss = @"
.pending{color:var(--muted);padding:10px 4px 0;font-size:.95rem;display:none}
.pending.err{color:var(--err)}
.saved{color:var(--muted);font-size:.85rem;margin-top:10px;display:none;word-break:break-all}
#note{display:none}
@media print{.pending,.saved{display:none!important}}";

    // Polls the state of the local server. The text only grows at the end, so new paragraphs are appended and the
    // scroll position is never touched, except to follow the end while the reader is already at the end.
    const string LiveScript = """
(function(){
let seq=-1,last='',done=false,fails=0,PLAIN='',EXACT='',exactLast='',canRegen=false,cur='book',tabsOn=false,timer=null;
const $=function(id){return document.getElementById(id)};
const content=$('content'),pending=$('pending'),note=$('note'),saved=$('saved'),btn=$('copy'),h1=$('title');
const exactBox=$('exact'),tabs=$('tabs'),te=$('tab-exact'),tb=$('tab-book'),regen=$('regen'),sel=$('style'),rbtn=$('regenbtn'),slabel=$('stylelabel');
function atBottom(){return window.innerHeight+window.scrollY>=document.documentElement.scrollHeight-80}
function updateRegen(){regen.style.display=(canRegen&&cur==='book')?'flex':'none'}
function setTab(w){
  cur=w;exactBox.style.display=w==='exact'?'block':'none';content.style.display=w==='exact'?'none':'block';
  te.className=w==='exact'?'on':'';tb.className=w==='exact'?'':'on';updateRegen();
}
te.addEventListener('click',function(){if(tabsOn)setTab('exact')});
tb.addEventListener('click',function(){if(tabsOn)setTab('book')});
function setHtml(html){
  if(html===last)return;
  const follow=atBottom(),y=window.scrollY;
  if(last&&html.indexOf(last)===0){content.insertAdjacentHTML('beforeend',html.slice(last.length))}
  else{content.innerHTML=html;window.scrollTo(0,y)}
  last=html;
  if(follow&&cur==='book')window.scrollTo(0,document.documentElement.scrollHeight);
}
function apply(s){
  seq=s.seq;PLAIN=s.plain||'';
  if(s.title){h1.textContent=s.title;document.title=s.title}
  if(s.exactHtml!=null){
    if(!tabsOn){tabsOn=true;tabs.style.display='flex';content.classList.add('book');setTab('book')}
    if(s.exactHtml!==exactLast){exactBox.innerHTML=s.exactHtml;exactLast=s.exactHtml}
    EXACT=s.exactPlain||'';
  }
  setHtml(s.html||'');
  canRegen=!!s.canRegen;
  sel.disabled=rbtn.disabled=(s.phase!=='done');
  if(s.phase==='done'&&s.style)sel.value=s.style;
  slabel.textContent=s.styleLabel||'';
  updateRegen();
  pending.textContent=s.pending||'';
  pending.style.display=s.pending?'block':'none';
  pending.className='pending'+(s.phase==='error'?' err':'');
  if(s.note){note.textContent=s.note;note.style.display='block'}
  if(s.saved){saved.textContent='נשמר ב: '+s.saved;saved.style.display='block'}
  done=(s.phase==='done'||s.phase==='error'||s.phase==='cancelled');
  if(done)fetch('ack?seq='+seq,{cache:'no-store'}).catch(function(){});
}
async function tick(){
  timer=null;
  try{
    const r=await fetch('state?since='+seq,{cache:'no-store'});
    if(r.status===200){fails=0;apply(await r.json())}
    else if(r.status===204){fails=0}
    else throw new Error('status '+r.status);
  }catch(e){
    if(++fails>=5){
      if(done){canRegen=false;updateRegen();pending.textContent='החיבור לתוכנה נסגר. אפשר להמשיך לקרוא את הדף, אך אי אפשר ליצור מחדש.'}
      else pending.textContent='החיבור לתוכנה נסגר. מה שתומלל נשמר בקובץ.';
      pending.style.display='block';
      return;
    }
  }
  // After the end the page keeps asking slowly while it can still create the text again: that tells the program the page is open.
  if(!done||canRegen)timer=setTimeout(tick,done?3000:1000);
}
rbtn.addEventListener('click',function(){
  if(rbtn.disabled)return;
  rbtn.disabled=sel.disabled=true;
  fetch('regen?style='+encodeURIComponent(sel.value),{cache:'no-store'}).then(function(r){
    if(r.status===204){done=false;if(timer)clearTimeout(timer);tick()}
    else{pending.textContent='לא ניתן ליצור מחדש כרגע.';pending.style.display='block';rbtn.disabled=sel.disabled=false}
  }).catch(function(){rbtn.disabled=sel.disabled=false});
});
function fallback(t){const a=document.createElement('textarea');a.value=t;a.style.position='fixed';a.style.opacity='0';document.body.appendChild(a);a.select();let ok=false;try{ok=document.execCommand('copy')}catch(e){}a.remove();return ok}
btn.addEventListener('click',async function(){
  const text=(tabsOn&&cur==='exact')?EXACT:PLAIN;
  let ok=false;
  try{await navigator.clipboard.writeText(text);ok=true}catch(e){ok=fallback(text)}
  const old=btn.textContent;btn.textContent=ok?'הועתק ✓':'ההעתקה נכשלה';btn.classList.toggle('done',ok);
  setTimeout(function(){btn.textContent=old;btn.classList.remove('done')},2000);
});
tick();
})();
""";

    /// <summary>The page opened when a transcription starts; the local server feeds it (see LiveServer).</summary>
    public static string LivePage(string title, string meta)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"he\" dir=\"rtl\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.AppendLine("<title>" + E(title) + "</title><style>" + Css + LiveCss + "</style></head><body><div class=\"wrap\">");
        sb.AppendLine("<header><div><h1 id=\"title\">" + E(title) + "</h1><div class=\"meta\">" + E(meta) + "</div></div>");
        sb.AppendLine("<button id=\"copy\" type=\"button\">העתק הכל</button></header>");
        sb.AppendLine("<div class=\"note\" id=\"note\"></div>");
        sb.AppendLine("<div class=\"tabs\" id=\"tabs\" style=\"display:none\"><button type=\"button\" id=\"tab-exact\">תמלול מדויק</button><button type=\"button\" id=\"tab-book\" class=\"on\">נוסח כתוב</button></div>");
        sb.AppendLine("<div class=\"regen\" id=\"regen\"><label for=\"style\">סגנון:</label><select id=\"style\"><option value=\"auto\">אוטומטי</option><option value=\"prose\">פרוזה רציפה</option><option value=\"dialogue\">חלוקה לדוברים</option></select><button type=\"button\" id=\"regenbtn\">צור מחדש</button><span class=\"meta\" id=\"stylelabel\"></span></div>");
        sb.AppendLine("<div class=\"card\" id=\"exact\" style=\"display:none\"></div>");
        sb.AppendLine("<div class=\"card\" id=\"content\"></div>");
        sb.AppendLine("<div class=\"pending\" id=\"pending\" style=\"display:block\">מתמלל...</div>");
        sb.AppendLine("<div class=\"saved\" id=\"saved\"></div>");
        sb.AppendLine("<footer>הופק באמצעות בינה מלאכותית. ייתכנו אי-דיוקים, ולכן כדאי לבדוק פרטים חשובים מול המקור.</footer></div>");
        sb.AppendLine("<script>" + LiveScript + "</script></body></html>");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ errors

    public static string ErrorPage(Exception ex, string fileName, JobKind kind)
    {
        string what, happened;
        var todo = new List<string>();
        string? tech = null;

        if (ex is AppException ae)
        {
            tech = ae.Technical ?? ae.Message;
            if (ae.Provider != null)
            {
                what = "שגיאה מול " + ae.Provider;
                happened = ae.Message;
                todo.Add("פתח את ההגדרות המתקדמות ולחץ <b>מנועי AI ומפתחות</b>: בדוק שהמפתח תקין, ששם הדגם עדכני, ושיש יתרה בחשבון.");
                todo.Add("אפשר לעבור באותו מקום למנוע אחר, למשל Gemini, ולנסות שוב.");
            }
            else switch (ae.Kind)
            {
                case ErrKind.NoKey:
                    what = "חסר מפתח API של Gemini";
                    happened = "כדי להשתמש בתמלול ובסיכום צריך מפתח API חינמי מ-Google, והוא עדיין לא הוגדר.";
                    todo.Add("היכנס ל-<a href=\"https://aistudio.google.com/apikey\">aistudio.google.com/apikey</a> עם חשבון Google ולחץ <b>Create API key</b>.");
                    todo.Add("הפעל שוב את קובץ ההתקנה <code>GeminiMenu-Setup.exe</code>, הדבק את המפתח ולחץ <b>התקן / עדכן</b>.");
                    todo.Add("או ערוך ידנית את הקובץ <code>" + E(AppConfig.FilePath) + "</code> ושים את המפתח בשדה <code>apiKey</code>.");
                    break;
                case ErrKind.BadKey:
                    what = "Gemini דחה את מפתח ה-API";
                    happened = "המפתח השמור אינו תקין, פג תוקפו או שאין לו הרשאה.";
                    todo.Add("צור מפתח חדש ב-<a href=\"https://aistudio.google.com/apikey\">aistudio.google.com/apikey</a>.");
                    todo.Add("הפעל שוב את <code>GeminiMenu-Setup.exe</code> והדבק את המפתח החדש, או עדכן את <code>apiKey</code> בקובץ <code>" + E(AppConfig.FilePath) + "</code>.");
                    todo.Add("ודא שהמפתח הועתק במלואו, בלי רווחים בתחילתו או בסופו.");
                    break;
                case ErrKind.Quota:
                    what = "הגעת למגבלת השימוש של Gemini";
                    happened = "במסלול החינמי יש מגבלה על מספר הבקשות בדקה ובמשך היום. ניסינו כמה פעמים ולא הצלחנו.";
                    todo.Add("המתן כמה דקות ונסה שוב. אם המגבלה היומית נוצלה, נסה מחר.");
                    todo.Add("בבחירה של כמה קבצים יחד, כל קובץ נשלח בנפרד ומנצל את המגבלה, ולכן כדאי לבחור פחות קבצים בכל פעם.");
                    todo.Add("אפשר לבדוק את השימוש ב-<a href=\"https://aistudio.google.com/usage\">AI Studio</a> או לעבור למסלול בתשלום.");
                    break;
                case ErrKind.Overloaded:
                    what = "Gemini עמוס כרגע";
                    happened = "ניסינו כמה פעמים, גם במודל חלופי, אבל השרת של Google לא הצליח לענות.";
                    todo.Add("נסה שוב בעוד כמה דקות. עומסים כאלה בדרך כלל עוברים מהר.");
                    todo.Add("אם הבעיה נמשכת, ייתכן שמדובר בתקלה אצל Google: <a href=\"https://aistudio.google.com/status\">דף הסטטוס</a>.");
                    break;
                case ErrKind.Network:
                    what = "אין תקשורת עם Gemini";
                    happened = "לא הצלחנו להתחבר לשרת של Google, או שהחיבור נותק.";
                    todo.Add("בדוק שיש חיבור לאינטרנט ונסה שוב.");
                    todo.Add("אם יש חומת אש או סינון אינטרנט, ודא שהכתובת <code>generativelanguage.googleapis.com</code> מותרת.");
                    todo.Add("בקבצים גדולים החיבור עלול להיות איטי מדי. נסה קובץ קטן יותר.");
                    break;
                case ErrKind.NotFound:
                    what = "המודל של Gemini לא נמצא";
                    happened = "שם המודל שבהגדרות כבר אינו זמין.";
                    todo.Add("פתח את <code>" + E(AppConfig.FilePath) + "</code> ושנה את השדה <code>model</code> לשם מודל עדכני, למשל <code>gemini-2.5-flash</code>.");
                    todo.Add("רשימת המודלים: <a href=\"https://ai.google.dev/gemini-api/docs/models\">ai.google.dev/gemini-api/docs/models</a>.");
                    break;
                case ErrKind.Blocked:
                    what = "Gemini לא החזיר תוצאה";
                    happened = ae.Message;
                    todo.Add("נסה שוב. לפעמים הניסיון השני מצליח.");
                    todo.Add("ודא שיש בקובץ דיבור או טקסט ברור.");
                    break;
                case ErrKind.BadRequest:
                    what = "Gemini לא קיבל את הבקשה";
                    happened = "הקובץ או הבקשה לא התקבלו, למשל בגלל פורמט שאינו נתמך או קובץ גדול או פגום.";
                    todo.Add("נסה להמיר את הקובץ לפורמט נפוץ (לשמע: MP3 או WAV, למסמך: PDF).");
                    todo.Add("ודא שהקובץ נפתח כרגיל במחשב ושאינו מוגן בסיסמה.");
                    break;
                case ErrKind.Unsupported:
                    what = "סוג הקובץ אינו נתמך";
                    happened = ae.Message;
                    todo.Add("תמלול עובד על קובצי שמע (wav, mp3, m4a, ogg, amr, flac, aac, wma, opus) ועל סרטוני mp4.");
                    todo.Add("סיכום עובד על pdf, txt, docx ו-md.");
                    break;
                case ErrKind.FileProblem:
                    what = "הייתה בעיה בקובץ";
                    happened = ae.Message;
                    todo.Add("ודא שהקובץ קיים, נפתח כרגיל ואינו פתוח או נעול על ידי תוכנה אחרת.");
                    break;
                default:
                    what = "משהו השתבש";
                    happened = ae.Message;
                    todo.Add("נסה שוב. אם הבעיה חוזרת, העתק את הפרטים הטכניים שבתחתית הדף ושלח למי שמתחזק את הכלי.");
                    break;
            }
        }
        else
        {
            what = "משהו השתבש";
            happened = "אירעה שגיאה לא צפויה.";
            todo.Add("נסה שוב. אם הבעיה חוזרת, העתק את הפרטים הטכניים שבתחתית הדף ושלח למי שמתחזק את הכלי.");
            tech = ex.GetType().Name + ": " + ex.Message;
        }

        var body = new StringBuilder();
        body.AppendLine("<section><h2>" + E(what) + "</h2><p>" + E(happened) + "</p></section>");
        body.AppendLine("<section><h2>מה אפשר לעשות</h2><ol>" + string.Concat(todo.Select(t => "<li>" + t + "</li>")) + "</ol></section>");
        if (!string.IsNullOrWhiteSpace(tech))
            body.AppendLine("<details><summary>פרטים טכניים</summary><pre>" + E(tech!) + "</pre></details>");

        var title = kind == JobKind.Transcribe ? "התמלול לא הושלם" : "הסיכום לא הושלם";
        return Shell(title, fileName + "  ·  " + HebrewDate.Stamp(DateTime.Now, ShowHebrewDate), body.ToString(), null, null, "err");
    }

    // ------------------------------------------------------------------ saving

    static string Unique(string dir, string baseName, string suffix, string extension)
    {
        var p = Path.Combine(dir, $"{baseName} - {suffix}{extension}");
        for (int i = 2; File.Exists(p); i++) p = Path.Combine(dir, $"{baseName} - {suffix} ({i}){extension}");
        return p;
    }

    /// <summary>Saves next to the source file; falls back to the temp folder if that folder is not writable.</summary>
    /// <summary>Optional folder from the settings; empty = next to the source file.</summary>
    public static string? OutputDir { get; set; }

    /// <summary>Show the Hebrew date beside the regular date in the header of the result pages (setting "HebrewDates").</summary>
    public static bool ShowHebrewDate { get; set; } = true;

    /// <summary>Picks a free file name next to the source (or in the output folder, or the temp folder) and lets <paramref name="write"/> create the file.</summary>
    static string SaveWith(string sourceFile, string suffix, string extension, Action<string> write)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(sourceFile)) ?? ".";
        if (!string.IsNullOrWhiteSpace(OutputDir))
        {
            try { Directory.CreateDirectory(OutputDir); dir = OutputDir; } catch { /* keep the default folder */ }
        }
        var baseName = Path.GetFileNameWithoutExtension(sourceFile);
        try
        {
            var p = Unique(dir, baseName, suffix, extension);
            write(p);
            return p;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var tmp = Path.Combine(Path.GetTempPath(), "GeminiMenu");
            Directory.CreateDirectory(tmp);
            var p = Unique(tmp, baseName, suffix, extension);
            write(p);
            return p;
        }
    }

    static string SaveContent(string sourceFile, string suffix, string content, string extension) =>
        SaveWith(sourceFile, suffix, extension, p => File.WriteAllText(p, content, new UTF8Encoding(true)));

    public static string Save(string sourceFile, string suffix, string html) => SaveContent(sourceFile, suffix, html, ".html");

    public static string SaveText(string sourceFile, string suffix, string text) => SaveContent(sourceFile, suffix, text, ".txt");

    public static string SaveSrt(string sourceFile, string suffix, string srt) => SaveContent(sourceFile, suffix, srt, ".srt");

    /// <summary>Word file: real headings, right-to-left paragraphs, review markers highlighted.</summary>
    public static string SaveDocx(string sourceFile, string suffix, JobResult result)
    {
        var title = result.Title ?? (result.Kind == JobKind.Transcribe ? "תמלול" : "סיכום");
        var text = result.MarkdownText ?? result.PlainText;
        return SaveWith(sourceFile, suffix, ".docx", p => DocxWriter.Save(p, title, text, result.Note));
    }
}
