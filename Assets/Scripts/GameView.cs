// 카오라인 화면 (스펙 v6): 태블릿 한 장. 위 작업표시줄 | 왼쪽 State | 가운데 화면(앱·이벤트) | 오른쪽 탐색·업로드·냉각.
// 규칙: 색은 32색(Pal)만, 검정은 글자에만, 깜빡임 없음. 결과는 문장 대신 도장 + 변화 줄.
// shortcut: IMGUI와 코드로 만든 텍스처뿐. 픽셀 아트가 나오면 uGUI/UI Toolkit으로 바꾸고 GameState는 그대로 쓴다.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Kaomoji.GameData;

namespace Kaomoji
{
    public class GameView : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (FindAnyObjectByType<GameView>() == null) new GameObject("Kaoline").AddComponent<GameView>(); }

        enum App { None, Sns, Dict, Traits, Home, Settings }

        // 32색 중 쓰는 것들 (스펙 17-1 쓰임 표)
        static class Pal
        {
            public const string Letterbox = "#DFD5F7", BgTop = "#CBECFF", BgBottom = "#FFD3EC", SmearTop = "#F5D8F6", SmearBottom = "#EEB1F7",
                Bezel = "#CCB8F7", Lightest = "#ECFEFF", WinFace = "#E8F6FF", Line = "#CCB8F7", Gray = "#D6DAE5",
                TitleA = "#FFA9DE", TitleB = "#BAE2FC", ErrA = "#F29CFF", ErrB = "#FFA4D5", Purple = "#D5B7F5", PurpleDeep = "#E3D0FD",
                BtnFace = "#FFDCF2", BtnLight = "#FFE3FA", BtnDark = "#EEB1F7", BtnPress = "#FFB9DE",
                Paper = "#FFDDF8", PaperDark = "#F1CCF5", Bubble = "#D8EFFF", BubbleDark = "#BAE2FC", Taskbar = "#FFC1F2",
                Hot = "#F29CFF", BarBg = "#E2F5F9", BarFollow = "#CCB8F7", BarSus = "#F29CFF", BarHeat = "#FFA4D5", Curtain = "#D5B7F5";
        }

        class Note { public string Title, Body; public float T0; }
        class Step { public string Target, Text; public Func<bool> Done, When; public bool Next; }

        static float VW = 1280;
        const float VH = 720, Bezel = 18, BarH = 38, SideW = 240, ToastW = 330, ToastH = 80, CoachW = 300;

        GameState S;
        App app;
        int snsTab, dictTab;          // SNS: 0 피드, 1 DM, 2 업로드 / 사전: 0 카오모지, 1 단어
        bool exploring, coolMenu;
        int target = -1, cardSel = -1, wordSel = -1;
        Emo eye = Emo.Neutral, mouth = Emo.Neutral;
        Decor decor;
        readonly Dictionary<int, (Result r, string delta)> replyFx = new();
        (Result r, string delta, bool? jackpot, string scene, string face, int comments)? uploadFx;
        (Result r, Emo? mouth, string delta)? dmFx;
        string coolFx;
        int diaryPick = -1;
        float hoverHeat = -1, hoverNext = -1;
        Vector2 scroll;

        readonly List<Note> toasts = new();
        readonly List<string> hqLog = new();
        List<Step> steps;
        int step;
        readonly HashSet<string> ordersSent = new();
        int orderDay;
        readonly Dictionary<string, Rect> anchors = new();
        Vector2 origin;
        Action pending; // 버튼 동작은 다음 Update에서 실행해 IMGUI 레이아웃 불일치를 피한다

        float curtainT = -99, shutT = -99, noiseUntil = -9;
        bool curtainSwitched = true, shutSwitched = true;
        Memory? sleepPick;
        int curtainDay;

        Font dot, body, round; // DotGothic16: 카오모지·숫자 / Gowun Dodum: 본문 / Dongle: 제목
        GUIStyle label, small, dotStyle, faceStyle, roundStyle, panel, titleStyle, errTitle, btn, offBtn, card, bubble, stampStyle,
                 taskbar, toastStyle, coachStyle, tabOn, tabOff, badge, darkBox;
        readonly Dictionary<Emo, GUIStyle> chips = new(), partBtn = new(), partSel = new();
        readonly Dictionary<string, Texture2D> texCache = new();
        Texture2D bgDay, bgSmear, bgPurple, noise;

        // ---------- 수명 주기 ----------

        void Awake()
        {
            var map = Resources.Load<TextAsset>("Unlocks");
            if (map != null) UnlockTable = ParseUnlocks(map.text);
            dot = Resources.Load<Font>("Fonts/DotGothic16-Regular");
            body = Resources.Load<Font>("Fonts/GowunDodum-Regular");
            round = Resources.Load<Font>("Fonts/Dongle-Regular");
            NewGame(new HashSet<Feature>());
        }

        void NewGame(HashSet<Feature> off)
        {
            S = new GameState { Off = off };
            app = App.None; exploring = coolMenu = false;
            replyFx.Clear(); uploadFx = null; dmFx = null; coolFx = null;
            toasts.Clear(); hqLog.Clear(); ordersSent.Clear(); step = 0;
            bool Morning1() => S.Day == 1 && S.Slot == Slot.Morning;
            steps = new List<Step>
            {
                new() { Target = "state", Text = $"관제실이다. 이 태블릿은 우리가 지켜본다.\n임무: {Balance.Days}일 안에 팔로워 {Balance.FollowerGoal:#,0}. 들키지 마라.", Next = true },
                new() { Target = "dm", Text = "아침 DM이다. 상대 기분에 맞는 눈을 골라 보내라.", Done = () => S.Dm.R != null && dmFx == null },
                new() { Target = "btn_explore", Text = "[탐색]하라.", Done = () => exploring || !Morning1() },
                new() { Target = "post_0", Text = "■는 네가 못 읽는 글자다.\n이모지와 사진으로 기분을 짐작하라.", Next = true, Done = () => !Morning1(), When = () => exploring },
                new() { Target = "reply_0", Text = "[답장] → 눈과 입 → [보내기].", Done = () => S.Replies.Any(r => r != null) || !Morning1(), When = () => exploring },
                new() { Target = "close", Text = "다 답했으면 × 로 닫아라.\n닫아야 시간이 흐른다.", Done = () => !Morning1(), When = () => S.Replies.All(r => r != null) },
                new() { Target = "btn_explore", Text = "오후다. 밤까지 같은 식으로.", Next = true, Done = () => S.Day > 1 || S.Slot == Slot.Sleep },
                new() { Target = "diary", Text = "오늘 장면 하나를 골라 붙여라.\n그 장면이 내일을 돕는다.", Done = () => S.Day > 1, When = () => S.Slot == Slot.Sleep },
            };
        }

        // 관제실 = 튜토리얼: 처음 마주친 순간 코치 상자로 한 번. 하루 하나까지 (급한 것은 바로)
        IEnumerable<(string key, string target, string text, bool urgent, Func<bool> when)> Orders() => new (string, string, string, bool, Func<bool>)[]
        {
            ("card", "btn_upload", "맞힌 글은 소재가 된다. [업로드]에 써라.", false, () => S.On(Feature.Upload) && S.Cards.Count > 0),
            ("heat", "bar_heat", "머리가 뜨겁다. 해독 과열이 100이면 위험하다.\n잠이 조금 식혀 준다.", true, () => S.Heat >= Balance.NoiseFrom),
            ("sus", "bar_sus", "!? 의심도. 100이면 끝이다.", true, () => S.Sus > 0),
            ("home", "btn_cool", "[냉각]: 고향 주파수로 식힐 수 있다.", false, () => S.On(Feature.HomeFreq)),
            ("words", "icon_dict", "기호 묶음이 보인다. [사전]에서 그림을 짝지어라.\n셋이 모이면 확인할 수 있다.", false, () => S.On(Feature.Words) && S.SeenWords.Count > 0),
        };

        Step Cur => step < steps.Count ? steps[step] : null;
        bool Overlay => !CurtainDone || !ShutDone;
        bool CoachVisible => Cur != null && !Overlay && S.Ending == Ending.None && (Cur.When?.Invoke() ?? true);

        void Update()
        {
            if (pending != null) { var a = pending; pending = null; a(); }
            while (Cur?.Done?.Invoke() == true) step++;
            if (Cur == null && !Overlay && S.Ending == Ending.None
                && Orders().FirstOrDefault(o => !ordersSent.Contains(o.key) && (o.urgent || orderDay != S.Day) && o.when()) is { key: not null } o)
            {
                ordersSent.Add(o.key);
                if (!o.urgent) orderDay = S.Day;
                steps.Add(new Step { Target = o.target, Text = o.text, Next = true });
            }
            if (Cur != null && (hqLog.Count == 0 || hqLog[hqLog.Count - 1] != Cur.Text) && CoachVisible) hqLog.Add(Cur.Text);
            if (S.NoiseMsg != null)
            {
                noiseUntil = Time.time + 1f; // 그림체 밖에서 덮치는 노이즈 1초. 팔레트 예외는 이것뿐
                Toast("~ OVERHEAT", S.NoiseMsg);
                S.NoiseMsg = null;
            }
            if (S.JustShutDown)
            {
                S.JustShutDown = false;
                shutT = Time.time; shutSwitched = false;
                noiseUntil = Time.time + ShutRiot;
            }
            if (!shutSwitched && Time.time - shutT >= ShutHalt)
            {
                shutSwitched = true;
                curtainDay = S.Day;
                S.ForceEndDay();
                ResetDayView();
            }
            if (S.OutburstNews && ShutDone)
            {
                // 다음 날 아침에야 안다: 밤새 외계어를 터뜨렸다
                S.OutburstNews = false;
                foreach (var p in People.Where(p => S.Day > p.Day)) Toast($"✉ {p.Icon}", p.Outburst);
            }
            if (!curtainSwitched && Time.time - curtainT >= CurtainIn)
            {
                curtainSwitched = true;
                S.Sleep(sleepPick);
                ResetDayView();
            }
        }

        void ResetDayView()
        {
            app = App.None; exploring = coolMenu = false;
            replyFx.Clear(); uploadFx = null; dmFx = null; coolFx = null; diaryPick = -1; target = -1; cardSel = -1;
            eye = mouth = Emo.Neutral; decor = null;
            if (Growth.TryGetValue(S.Day, out var g)) Toast("★ 성장", $"{g.stamp}  {g.what}");
        }

        void Toast(string title, string body) => toasts.Add(new Note { Title = title, Body = body, T0 = Time.time });

        void OnGUI()
        {
            InitStyles();
            if (Event.current.type == EventType.Repaint) { hoverHeat = hoverNext; hoverNext = -1; }
            if (Overlay && Event.current.type == EventType.MouseDown) Event.current.Use(); // 막·셧다운 중엔 아무것도 못 누른다
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Tex(Pal.Letterbox));
            float k = Mathf.Min(Screen.height / (VH + Bezel * 2), Screen.width / (1280 + Bezel * 2));
            VW = Screen.width / k - Bezel * 2;
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - VW * k) / 2, (Screen.height - VH * k) / 2, 0), Quaternion.identity, new Vector3(k, k, 1));

            GUI.DrawTexture(new Rect(0, 0, VW, VH), S.Sus >= 50 ? bgPurple : S.Heat >= Balance.NoiseFrom || S.BrokeDown ? bgSmear : bgDay);
            DrawTaskbar();
            DrawState();
            DrawButtons();
            DrawCenter();
            GUI.Box(new Rect(-Bezel, -Bezel, VW + Bezel * 2, VH + Bezel * 2), GUIContent.none, Framed(Pal.Bezel));
            DrawToasts();
            if (CoachVisible) DrawCoach();
            DrawCurtain();
            DrawShutdown();
            DrawNoise();
        }

        // ---------- 공통 ----------

        Rect Center => new(SideW + 20, BarH + 10, VW - SideW * 2 - 40, VH - BarH - 20);

        void Area(Rect r, GUIStyle st) { origin = r.position; GUILayout.BeginArea(r, st); }

        void Mark(string key)
        {
            if (Event.current.type != EventType.Repaint) return;
            var r = GUILayoutUtility.GetLastRect();
            anchors[key] = new Rect(r.x + origin.x, r.y + origin.y, r.width, r.height);
        }

        void HoverHeat(float h)
        {
            if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) hoverNext = S.Heat + h;
        }

        bool Btn(string t, Action act, bool on = true, GUIStyle st = null, params GUILayoutOption[] o)
        {
            if (!GUILayout.Button(t, on ? st ?? btn : offBtn, o) || !on) return false;
            pending = act;
            return true;
        }

        static string Fmt(Delta d)
        {
            string N(float v) => (v >= 0 ? "+" : "") + Mathf.RoundToInt(v);
            return $"♥{N(d.F)}  !?{N(d.S)}  ~{N(d.H)}";
        }

        void Stamp(Result r, string delta)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(ResultName(r), stampStyle);
            GUILayout.Label(delta, dotStyle);
            GUILayout.EndHorizontal();
        }

        void TitleBar(string title, Action onClose, string key = "close")
        {
            GUILayout.BeginHorizontal(titleStyle);
            GUILayout.Label("■ " + title, dotStyle);
            GUILayout.FlexibleSpace();
            if (onClose != null) { Btn("×", onClose, true, btn, GUILayout.Width(30)); Mark(key); }
            GUILayout.EndHorizontal();
        }

        // ---------- 작업표시줄 ----------

        void DrawTaskbar()
        {
            GUILayout.BeginArea(new Rect(0, 0, VW, BarH), taskbar);
            origin = Vector2.zero;
            GUILayout.BeginHorizontal();
            foreach (var (a, label, key) in new[] { (App.Sns, "SNS", "icon_sns"), (App.Dict, "사전", "icon_dict"), (App.Traits, "특성", "icon_traits"), (App.Home, "모행성", "icon_home"), (App.Settings, "⚙", "icon_set") })
            {
                Btn(label, () => Toggle(a), true, app == a ? tabOn : tabOff, GUILayout.Width(a == App.Settings ? 40 : 90));
                Mark(key);
            }
            GUILayout.FlexibleSpace();
            string slot = S.Slot switch { Slot.Morning => "오전", Slot.Afternoon => "오후", _ => "밤" };
            GUILayout.Label($"DAY {S.Day:00}  {slot}", new GUIStyle(dotStyle) { fontSize = 20 });
            GUILayout.Space(12);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // 아이콘을 다시 누르면 닫힌다. 탐색·업로드 중인 SNS를 닫으면 행동이 끝난다
        void Toggle(App a)
        {
            if (app == a) { CloseApp(); return; }
            if (app == App.Sns && (exploring || uploadFx != null)) CloseApp();
            app = a;
            scroll = Vector2.zero;
            if (a == App.Sns && !exploring) snsTab = S.Dm.R == null ? 1 : 0;
        }

        void CloseApp()
        {
            if (app == App.Sns && S.Busy) S.EndAction();
            if (app == App.Sns) { exploring = false; replyFx.Clear(); uploadFx = null; target = -1; cardSel = -1; }
            app = App.None;
        }

        // ---------- 왼쪽 State ----------

        void DrawState()
        {
            Area(new Rect(10, BarH + 10, SideW, VH - BarH - 20), panel);
            GUILayout.Label(S.LastFace ?? "(・_・)", faceStyle, GUILayout.Height(70));
            Mark("state");
            Bar("bar_f", "♥", S.Followers, Balance.FollowerGoal, Pal.BarFollow, -1);
            Bar("bar_sus", "!?", S.Sus, 100, Pal.BarSus, -1);
            Bar("bar_heat", "~", S.Heat, S.HeatMax, Pal.BarHeat, hoverHeat);
            GUILayout.Label($"🌐 정복 {Mathf.RoundToInt(S.Conquest * 100)}%", new GUIStyle(dotStyle) { fontSize = 20 });
            GUILayout.Space(12);
            // 감정 포스터 (장식)
            foreach (var e in PartOrder)
                GUILayout.Label($"{E[e].Shape} {E[e].Name}  {E[e].EyeL} {E[e].Mouth} {E[e].EyeR}", chips[e]);
            GUILayout.EndArea();
        }

        void Bar(string key, string icon, float v, float max, string color, float preview)
        {
            GUILayout.Label(preview >= 0 ? $"{icon} {v:0} → {Mathf.Clamp(preview, 0, max):0} / {max:0}" : $"{icon} {v:#,0} / {max:#,0}", dotStyle);
            var r = GUILayoutUtility.GetRect(SideW - 30, 14);
            GUI.DrawTexture(r, Tex(Pal.BarBg));
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(v / max), r.height), Tex(color));
            if (preview >= 0) GUI.DrawTexture(new Rect(r.x + r.width * Mathf.Clamp01(preview / max) - 1, r.y - 2, 3, r.height + 4), Tex(Pal.Hot));
            Mark(key);
        }

        // ---------- 오른쪽 버튼 ----------

        void DrawButtons()
        {
            Area(new Rect(VW - SideW - 10, BarH + 10, SideW, VH - BarH - 20), GUIStyle.none);
            string why = S.Dm.R == null ? "✉ DM 먼저" : S.Special != null ? "★ 선물" : S.Busy ? "… 결과창" : S.Slot == Slot.Sleep ? "zZ" : null;
            bool can = S.CanAct && !coolMenu;
            BigBtn("탐색", "말랑 (・ω・)🔍", "btn_explore", can, why, () => { exploring = true; app = App.Sns; snsTab = 0; target = -1; scroll = Vector2.zero; }, S.HeatPerAct);
            if (S.On(Feature.Upload))
                BigBtn("업로드", $"말랑 (・ω・)📷  소재 {S.Cards.Count}", "btn_upload", can && S.Cards.Count > 0, why ?? (S.Cards.Count == 0 ? "소재 0" : null),
                    () => { app = App.Sns; snsTab = 2; cardSel = 0; scroll = Vector2.zero; }, Balance.HeatAct);
            if (S.On(Feature.HomeFreq) || S.On(Feature.FastCool))
                BigBtn("냉각", "말랑 (－ω－)❄", "btn_cool", S.Dm.R != null && S.Ending == Ending.None && S.Slot != Slot.Sleep && !S.Busy, null, () => { coolMenu = true; app = App.None; }, -1);
            GUILayout.EndArea();
        }

        void BigBtn(string name, string scene, string key, bool on, string why, Action act, float heat)
        {
            GUILayout.BeginVertical(card);
            Btn($"<size=26>{name}</size>\n{scene}", act, on, btn, GUILayout.Height(110));
            if (on && heat > 0) HoverHeat(heat);
            Mark(key);
            if (!on && why != null) GUILayout.Label(why, badge); // 회색 대신 배지로 이유
            GUILayout.EndVertical();
            GUILayout.Space(8);
        }

        // ---------- 가운데 화면 ----------

        void DrawCenter()
        {
            var r = Center;
            Area(r, S.Sus >= 50 ? Framed(Pal.Purple) : panel);
            if (S.Ending != Ending.None && CurtainDone && ShutDone) DrawEnding();
            else if (app != App.None) DrawApp();
            else if (S.Special is { } sp) DrawSpecial(sp.who, sp.lv);
            else if (S.Dm.R == null || dmFx != null) DrawDm();
            else if (coolMenu || coolFx != null) DrawCool();
            else if (S.Slot == Slot.Sleep) DrawDiary();
            else DrawIdle();
            GUILayout.EndArea();
        }

        // 기본 화면: 픽셀 주인공, REC, 배터리. 과열이 오를수록 외계인처럼, 의심이 높으면 어그로 차림
        void DrawIdle()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("● REC", dotStyle);
            GUILayout.FlexibleSpace();
            int bat = Mathf.Clamp(4 - (int)(S.Heat / 25), 0, 4);
            GUILayout.Label(new string('▮', bat) + new string('▯', 4 - bat), dotStyle);
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            string face = S.Heat < 40 ? "(・_・)" : S.Heat < 70 ? "(・_・;)" : S.Heat < 100 ? "ζ(ﾟ_ﾟ;)ζ" : "ζζ(ﾟДﾟ)ζζ";
            if (S.BrokeDown) face = "ζ" + face + "ζ";
            GUILayout.Label(face, new GUIStyle(faceStyle) { fontSize = 80 });
            GUILayout.Label(S.Sus >= 50 ? "✚ ▓▓▓ ✚" : "◎ ☆ □", new GUIStyle(faceStyle) { fontSize = 30 });
            GUILayout.FlexibleSpace();
        }

        void DrawApp()
        {
            string title = app switch { App.Sns => "SNS", App.Dict => "사전", App.Traits => "특성", App.Home => "모행성 관제실", _ => "설정" };
            TitleBar(title, () => CloseApp());
            scroll = GUILayout.BeginScrollView(scroll); // 세로만. 튜토리얼 대상은 맨 위라 스크롤 전 좌표로 충분
            switch (app)
            {
                case App.Sns: DrawSns(); break;
                case App.Dict: DrawDict(); break;
                case App.Traits: DrawTraits(); break;
                case App.Home: DrawHome(); break;
                case App.Settings: DrawSettings(); break;
            }
            GUILayout.EndScrollView();
        }

        // ---------- DM (아침, 행동 칸을 쓰지 않는다) ----------

        void DrawDm()
        {
            var d = S.Dm;
            TitleBar($"✉ DM · {d.Who.Name}", null);
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            GUILayout.Label(d.Who.Icon, new GUIStyle(faceStyle) { fontSize = 40 }, GUILayout.Width(180));
            GUILayout.BeginVertical(bubble);
            if (S.On(Feature.Typing) && d.R == null) GUILayout.Label(new string('…', d.Msg.Strength), dotStyle);
            GUILayout.Label(d.Who.Kaomoji ? d.Msg.Text : Censor(d.Msg.Text, d.Who.Id.Length * 13 + S.Day, d.Who.Foreign ? 3 : 0), new GUIStyle(label) { fontSize = 22 });
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            Mark("dm");
            GUILayout.Space(10);
            if (dmFx is { } fx)
            {
                GUILayout.Label($"{d.Reply}   →   {Face(d.Msg.Mood, d.Msg.Mood)}", new GUIStyle(faceStyle) { fontSize = 34 });
                Stamp(fx.r, fx.delta);
                if (fx.mouth is { } m) GUILayout.Label($"입 획득  {E[m].Mouth}", chips[m]);
                Hearts(d.Who);
                Btn("▶", () => dmFx = null);
                return;
            }
            Builder(() =>
            {
                var res = S.AnswerDm(eye, mouth);
                dmFx = (res.r, res.mouth, Fmt(res.d));
                eye = mouth = Emo.Neutral;
            }, Balance.HeatAct);
        }

        void Hearts(Person p)
        {
            int lv = S.Level.GetValueOrDefault(p.Id), h = S.Hearts.GetValueOrDefault(p.Id);
            string partial = lv < 3 ? $" {h}/{Balance.AffNeed[lv]}" : "";
            GUILayout.Label($"{p.Icon}  {new string('♥', lv)}{new string('♡', 3 - lv)}{partial}", dotStyle);
        }

        // 호감 레벨업 특수 이벤트: SD 장면 + 선지 둘. 보상은 장식
        void DrawSpecial(Person p, int lv)
        {
            TitleBar($"★ {p.Name} ♥{lv}", null);
            GUILayout.FlexibleSpace();
            GUILayout.Label($"✦ {p.Icon} ✦  (・ω・)", new GUIStyle(faceStyle) { fontSize = 44 });
            GUILayout.Label(p.Special, new GUIStyle(label) { fontSize = 20, alignment = TextAnchor.MiddleCenter });
            GUILayout.Space(16);
            GUILayout.BeginHorizontal();
            for (int k = 0; k < p.Gifts.Length; k++) { int kk = k; Btn($"{Face(Emo.Neutral, Emo.Neutral, p.Gifts[k])}\n{p.Gifts[k].Name}", () => S.ChooseGift(kk), true, btn, GUILayout.Height(90)); }
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
        }

        // ---------- 냉각 ----------

        void DrawCool()
        {
            TitleBar("❄ 냉각", coolFx != null ? null : () => coolMenu = false);
            GUILayout.FlexibleSpace();
            if (coolFx != null)
            {
                GUILayout.Label("📡 ∿∿∿∿∿  (－ω－)", new GUIStyle(faceStyle) { fontSize = 40 });
                GUILayout.Label(coolFx, new GUIStyle(dotStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 22 });
                Btn("▶", () => { coolFx = null; S.EndAction(); });
                Mark("close");
                GUILayout.FlexibleSpace();
                return;
            }
            if (S.On(Feature.HomeFreq))
            {
                Btn($"고향 주파수\n~{Balance.HomeFreq - S.CoolBonus:0}", () => { coolMenu = false; coolFx = Fmt(S.CoolHome()); }, S.CanAct, btn, GUILayout.Height(80));
                HoverHeat(Balance.HomeFreq - S.CoolBonus);
            }
            if (S.On(Feature.FastCool))
            {
                Btn($"급성 냉각\n~{Balance.FastCool - S.CoolBonus:0}  · 오늘 기억 하나가 지워진다{(S.FastCoolRisky ? "  · !?+10" : "")}",
                    () => { coolMenu = false; Toast("❄ 급성 냉각", Fmt(S.CoolFast())); }, !S.FastCoolUsed, btn, GUILayout.Height(80));
                HoverHeat(Balance.FastCool - S.CoolBonus);
            }
            GUILayout.FlexibleSpace();
        }

        // ---------- 그림일기 (잠) ----------

        static string Sticker(Memory m) => m switch
        {
            Memory.DmWin => "✉ ♥", Memory.DmFail => "✉ …", Memory.ReplyGood => "@ ♥", Memory.ReplyBad => "@ …", _ => "▣ ♥",
        };

        void DrawDiary()
        {
            TitleBar($"그림일기 · DAY {S.Day}", null);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            for (int i = 0; i < S.Scenes.Count; i++)
            {
                int ii = i;
                Btn($"<size=34>{Sticker(S.Scenes[i])}</size>", () => diaryPick = ii, true, diaryPick == i ? tabOn : card, GUILayout.Width(120), GUILayout.Height(100));
            }
            for (int i = 0; i < S.Erased; i++) GUILayout.Label("", darkBox, GUILayout.Width(120), GUILayout.Height(100)); // 지워진 기억
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Mark("diary");
            if (Growth.TryGetValue(S.Day, out var g)) GUILayout.Label($"도장  {g.stamp}", new GUIStyle(stampStyle) { fontSize = 30 });
            GUILayout.Space(12);
            Btn("zZ", () =>
            {
                sleepPick = diaryPick >= 0 ? S.Scenes[diaryPick] : null;
                curtainT = Time.time; curtainSwitched = false; curtainDay = S.Day;
            }, S.Scenes.Count == 0 || diaryPick >= 0);
            GUILayout.FlexibleSpace();
        }

        // ---------- SNS ----------

        void DrawSns()
        {
            if (!exploring && cardSel < 0)
            {
                GUILayout.BeginHorizontal();
                Btn("피드", () => snsTab = 0, true, snsTab == 0 ? tabOn : tabOff);
                Btn("DM", () => snsTab = 1, true, snsTab == 1 ? tabOn : tabOff);
                GUILayout.EndHorizontal();
            }
            if (snsTab == 2) DrawUpload();
            else if (snsTab == 1) DrawDmTab();
            else for (int i = 0; i < S.Feed.Count; i++) DrawPost(i);
        }

        void DrawPost(int i)
        {
            var p = S.Feed[i];
            GUILayout.BeginVertical(card);
            GUILayout.BeginHorizontal();
            if (p.Mention) GUILayout.Label("@", badge, GUILayout.Width(26));
            GUILayout.Label(S.Conquest >= 0.9f && !p.Holdout ? CrowdFace(i) : Handle(p), dotStyle);
            if (S.On(Feature.Typing) && S.Replies[i] == null) GUILayout.Label(new string('…', Math.Min(3, p.Answers.Length + (p.WantsCreepy ? 2 : 0) + (p.Text.Count(c => c == '!') > 1 ? 1 : 0))), dotStyle);
            GUILayout.EndHorizontal();
            GUILayout.Label(Censor(p.Text, p.Id.Sum(c => c), 0, p.Holdout), new GUIStyle(label) { fontSize = 19 });
            Mark($"post_{i}");
            GUILayout.Label($"[사진] {p.Clue}", small);
            if (replyFx.TryGetValue(i, out var fx)) Stamp(fx.r, fx.delta);
            else if (exploring && S.Replies[i] == null)
            {
                if (target == i) Builder(() => SendReply(i), S.HeatPerAct);
                else { Btn("답장", () => { target = i; eye = mouth = Emo.Neutral; }, true, btn, GUILayout.Width(90)); Mark($"reply_{i}"); }
            }
            GUILayout.EndVertical();
        }

        void SendReply(int i)
        {
            var (r, d, syn) = S.Reply(i, eye, mouth);
            replyFx[i] = (r, Fmt(d));
            if (syn != null) Toast("★ 시너지", $"{syn.Name}  {Face(syn.Eye, syn.Mouth)}");
            target = -1; eye = mouth = Emo.Neutral;
        }

        void DrawDmTab()
        {
            foreach (var p in People.Where(p => S.Day >= p.Day)) Hearts(p);
            GUILayout.Space(6);
            foreach (var d in Enumerable.Reverse(S.DmHistory).Take(6))
                GUILayout.Label($"{d.Who.Icon}  {(d.Who.Kaomoji ? d.Msg.Text : Censor(d.Msg.Text, d.Who.Id.Length, d.Who.Foreign ? 3 : 0))}   ↩ {d.Reply}  [{ResultName(d.R.Value)}]", bubble);
        }

        void DrawUpload()
        {
            if (uploadFx is { } u)
            {
                GUILayout.Label($"[사진] {u.scene}", card, GUILayout.Height(80));
                GUILayout.Label(u.face + (u.jackpot != null ? "  ⌇ᛟ⟟⌇ᚱ" : ""), new GUIStyle(faceStyle) { fontSize = 34 }); // 과열: 외계어가 섞인다
                Stamp(u.r, u.delta + (u.jackpot == true ? "  ★×2" : ""));
                GUILayout.Label($"♥ {S.Followers / 3 + 7:#,0}", dotStyle); // 좋아요는 팔로워에 비례
                for (int c = 0; c < u.comments; c++) GUILayout.Label($"{Handle(Pool[(c * 37 + S.Day) % Pool.Count])}  {Censor(Pool[(c * 53 + S.Day) % Pool.Count].Text, c * 31, 0)}", small);
                return;
            }
            if (S.Cards.Count == 0) return;
            cardSel = Mathf.Clamp(cardSel, 0, S.Cards.Count - 1);
            GUILayout.BeginHorizontal();
            for (int k = 0; k < S.Cards.Count; k++) { int kk = k; Btn($"[사진]\n{S.Cards[k].Scene}", () => cardSel = kk, true, cardSel == k ? tabOn : card, GUILayout.Height(70)); }
            GUILayout.EndHorizontal();
            if (S.Decors.Count > 0)
            {
                GUILayout.BeginHorizontal();
                foreach (var dc in S.Decors.Distinct()) { var dd = dc; Btn($"{dc.L}{dc.R} {dc.Name}", () => decor = decor == dd ? null : dd, true, decor == dc ? tabOn : tabOff); }
                GUILayout.EndHorizontal();
            }
            if (S.Overheated) GUILayout.Label("~ 과열: 외계어가 섞인다", badge);
            Builder(() =>
            {
                var c = S.Cards[cardSel];
                var face = Face(eye, mouth, decor);
                var (r, d, jackpot) = S.Upload(cardSel, eye, mouth, decor);
                uploadFx = (r, Fmt(d), jackpot, c.Scene, face, Math.Min(12, 2 + S.Day % 4 + S.Followers / 800));
                eye = mouth = Emo.Neutral; decor = null;
            }, Balance.HeatAct, "▣ 게시");
        }

        // ---------- 카오모지 조립 (DM, 답장, 업로드 공용). 눈이 감정을 정한다 ----------

        void Builder(Action send, float heat, string sendLabel = "보내기")
        {
            GUILayout.Label(Face(eye, mouth, decor), new GUIStyle(faceStyle) { fontSize = 36 });
            GUILayout.BeginHorizontal();
            GUILayout.Label("눈", small, GUILayout.Width(24));
            foreach (var e in PartOrder) { var ee = e; Btn($"{E[e].EyeL} {E[e].EyeR}", () => eye = ee, true, eye == e ? partSel[e] : partBtn[e]); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("입", small, GUILayout.Width(24));
            foreach (var e in PartOrder)
            {
                var ee = e;
                if (S.Mouths.Contains(e)) Btn(E[e].Mouth, () => mouth = ee, true, mouth == e ? partSel[e] : partBtn[e]);
                else GUILayout.Label("?", offBtn);
            }
            GUILayout.EndHorizontal();
            Btn(sendLabel, send);
            HoverHeat(heat);
        }

        // ---------- 글 가리기: ■ 검열, 보이는 글자 몇 개, 단어 기호, 전염 ----------

        static readonly string[] FanFaces = { "(・_・)", "(・o・)", "(・-・)", "(・。・)" }; // 정답과 무관한 무표정
        string CrowdFace(int seed) => S.Conquest >= 0.8f && S.LastFace != null ? S.LastFace : FanFaces[Math.Abs(seed) % FanFaces.Length];

        string Censor(string text, int seed, int extraLetters, bool holdout = false)
        {
            bool contagion = S.On(Feature.Contagion) && !holdout;
            int hangul = text.Count(IsHangul), show = S.Letters(hangul) + extraLetters, idx = 0;
            var toks = text.Split(' ').Select((tok, t) =>
            {
                if (contagion && S.Conquest >= 0.4f && (seed * 31 + t * 57) % 100 < (S.Conquest - 0.3f) * 100 && tok.Any(IsHangul)) return CrowdFace(seed + t);
                int w = S.On(Feature.Words) ? Enumerable.Range(0, Words.Length).Where(i => tok.StartsWith(Words[i].Text)).DefaultIfEmpty(-1).First() : -1;
                string head = w < 0 ? "" : S.KnownWords.Contains(w) ? Words[w].Text : Words[w].Glyph;
                string rest = w < 0 ? tok : tok.Substring(Words[w].Text.Length);
                var chars = rest.Select(c =>
                {
                    if (!IsHangul(c)) return c;
                    int k = idx++;
                    return (k * 7 + seed) % Math.Max(1, hangul) < show ? c : '■';
                });
                return head + new string(chars.ToArray());
            });
            var s = string.Join(" ", toks);
            if (contagion && S.Conquest >= 0.3f) s += " " + CrowdFace(seed);
            return s;
        }

        static bool IsHangul(char c) => c >= '가' && c <= '힣';

        // ---------- 사전 · 특성 · 모행성 · 설정 ----------

        void DrawDict()
        {
            GUILayout.BeginHorizontal();
            Btn("카오모지", () => dictTab = 0, true, dictTab == 0 ? tabOn : tabOff);
            if (S.On(Feature.Words)) Btn("단어", () => dictTab = 1, true, dictTab == 1 ? tabOn : tabOff);
            GUILayout.EndHorizontal();
            if (dictTab == 1 && S.On(Feature.Words)) { DrawWords(); return; }
            foreach (var e in PartOrder)
                GUILayout.Label($"{E[e].Shape} {E[e].Name}   눈 {E[e].EyeL} {E[e].EyeR}   입 {(S.Mouths.Contains(e) ? E[e].Mouth : "?")}", chips[e]);
            GUILayout.Space(8);
            foreach (var s in Synergies)
                GUILayout.Label(S.FoundSynergies.Contains(s.Name) ? $"★ {s.Name}  {Face(s.Eye, s.Mouth)}" : "★ ?  ( ? ? ? )", dotStyle);
        }

        // 기호마다 그림 카드를 연필로 짝짓고, 셋이 모이면 확인. 셋 다 맞아야 잉크로 확정
        void DrawWords()
        {
            for (int page = 0; page < Words.Length / PageSize; page++)
            {
                var ids = Enumerable.Range(page * PageSize, PageSize).Where(S.SeenWords.Contains).ToList();
                if (ids.Count == 0) continue;
                GUILayout.BeginHorizontal(card);
                foreach (var i in ids)
                {
                    int ii = i;
                    string guess = S.KnownWords.Contains(i) ? $"{Words[i].Pic} {Words[i].Text}" : S.Guess.TryGetValue(i, out var g) ? $"✎ {Words[g].Pic}" : "✎ ?";
                    Btn($"{Words[i].Glyph}\n{guess}", () => wordSel = wordSel == ii ? -1 : ii, !S.KnownWords.Contains(i), wordSel == i ? tabOn : tabOff, GUILayout.Width(110), GUILayout.Height(60));
                }
                int pg = page;
                if (S.PageReady(page) && !S.KnownWords.Contains(page * PageSize))
                    Btn("확인", () => Toast("사전", S.CheckPage(pg) ? "✔ 잉크로 확정" : "✘ 하나 이상 틀렸다"), true, btn, GUILayout.Width(70));
                GUILayout.EndHorizontal();
            }
            if (wordSel < 0) return;
            GUILayout.BeginHorizontal();
            for (int k = 0; k < Words.Length; k++) { int kk = k; Btn(Words[k].Pic, () => { S.Guess[wordSel] = kk; wordSel = -1; }, true, tabOff); }
            GUILayout.EndHorizontal();
        }

        void DrawTraits()
        {
            foreach (var g in Growth.Where(g => S.Day >= g.Key)) GUILayout.Label($"🎓 {g.Value.stamp}   {g.Value.what}", card); // 앞으로 얻을 성장은 보여 주지 않는다
        }

        void DrawHome()
        {
            foreach (var m in Enumerable.Reverse(hqLog)) GUILayout.Label($"> {m}", bubble);
        }

        void DrawSettings()
        {
            foreach (Feature f in Enum.GetValues(typeof(Feature)))
            {
                var (name, what) = FeatureInfo[f];
                bool on = !S.Off.Contains(f);
                GUILayout.BeginHorizontal(card);
                Btn(on ? "ON" : "OFF", () => { if (on) S.Off.Add(f); else S.Off.Remove(f); }, true, on ? tabOn : tabOff, GUILayout.Width(56));
                GUILayout.Label($"{name} ({S.Unlocks[f].Day}일차)  {what}", small);
                GUILayout.EndHorizontal();
            }
            Btn("처음부터", () => NewGame(new HashSet<Feature>(S.Off)));
        }

        // ---------- 엔딩 ----------

        void DrawEnding()
        {
            var (title, text, _) = Endings[S.Ending];
            GUILayout.FlexibleSpace();
            GUILayout.Label(title, new GUIStyle(roundStyle) { fontSize = 64, alignment = TextAnchor.MiddleCenter });
            GUILayout.Label(text, new GUIStyle(label) { fontSize = 22, alignment = TextAnchor.MiddleCenter });
            GUILayout.Space(16);
            foreach (var e in Endings.Where(e => e.Key != S.Ending)) GUILayout.Label($"놓친 {e.Value.title}: {e.Value.missed}", small); // 다회차용
            Btn("처음부터", () => NewGame(new HashSet<Feature>(S.Off)));
            GUILayout.FlexibleSpace();
        }

        // ---------- 코치 상자: 대상 아래 → 위 → 오른쪽 → 왼쪽. 대상을 가리지 않는다 ----------

        void DrawCoach()
        {
            if (!anchors.TryGetValue(Cur.Target, out var t)) return;
            float h = 92;
            var tries = new[] { new Rect(t.x, t.yMax + 6, CoachW, h), new Rect(t.x, t.y - h - 6, CoachW, h), new Rect(t.xMax + 6, t.y, CoachW, h), new Rect(t.x - CoachW - 6, t.y, CoachW, h) };
            var r = tries.FirstOrDefault(c => c.x >= 0 && c.y >= BarH && c.xMax <= VW && c.yMax <= VH);
            if (r.width == 0) r = tries[0];
            GUI.Box(new Rect(t.x - 3, t.y - 3, t.width + 6, t.height + 6), GUIContent.none, Framed(Pal.Hot));
            GUILayout.BeginArea(r, coachStyle);
            GUILayout.Label("말랑 · 관제실", dotStyle);
            GUILayout.Label(Cur.Text, small);
            if (Cur.Next) Btn("(・_・)ゞ", () => step++, true, btn, GUILayout.Width(90));
            GUILayout.EndArea();
        }

        // ---------- 연출: 토스트, 막, 셧다운, 노이즈 ----------

        const float ToastRise = 0.35f, ToastHold = 3.5f;

        void DrawToasts()
        {
            toasts.RemoveAll(t => Time.time - t.T0 > ToastRise * 2 + ToastHold);
            for (int i = 0; i < toasts.Count; i++)
            {
                var t = toasts[i];
                float age = Time.time - t.T0;
                float p = age < ToastRise ? age / ToastRise : age < ToastRise + ToastHold ? 1 : 1 - (age - ToastRise - ToastHold) / ToastRise;
                float y = Mathf.Lerp(VH, VH - 10 - ToastH - (toasts.Count - 1 - i) * (ToastH + 8), 1 - (1 - p) * (1 - p));
                GUILayout.BeginArea(new Rect(VW - ToastW - 12, y, ToastW, ToastH), toastStyle);
                GUILayout.Label(t.Title, errTitle);
                GUILayout.Label(t.Body, small);
                GUILayout.EndArea();
            }
        }

        const float CurtainIn = 0.6f, CurtainEndText = 1.0f, CurtainHold = 2.0f;
        bool CurtainDone => Time.time - curtainT > CurtainIn * 2 + CurtainHold;

        void DrawCurtain()
        {
            float t = Time.time - curtainT;
            if (CurtainDone) return;
            float p = t < CurtainIn ? t / CurtainIn : t < CurtainIn + CurtainHold ? 1 : 1 - (t - CurtainIn - CurtainHold) / CurtainIn;
            float W = VW + Bezel * 2, H = (VH + Bezel * 2) * p;
            GUI.DrawTexture(new Rect(-Bezel, -Bezel, W, H), Tex(Pal.Curtain));
            if (p < 1) return;
            var big = new GUIStyle(roundStyle) { fontSize = 72, alignment = TextAnchor.MiddleCenter };
            string line = t < CurtainIn + CurtainEndText ? $"{curtainDay}일차 종료" : S.Ending != Ending.None ? "…" : $"{S.Day}일차";
            GUI.Label(new Rect(0, VH / 2 - 60, VW, 90), line, big);
        }

        // 셧다운: 폭주 1초 → CRT 꺼짐 0.7초 → SYSTEM HALT 약 2.9초 → 느린 REBOOT 4초 → N일차
        const float ShutRiot = 1.0f, ShutOff = 1.7f, ShutHalt = 4.6f, LoadTime = 4.0f, ShutDay = ShutHalt + LoadTime, ShutEnd = ShutDay + 1.4f;
        bool ShutDone => Time.time - shutT > ShutEnd;

        void DrawShutdown()
        {
            float t = Time.time - shutT;
            if (ShutDone) return;
            float W = VW + Bezel * 2, H = VH + Bezel * 2;
            var cover = Tex(Pal.Bezel);
            var big = new GUIStyle(dotStyle) { fontSize = 40, alignment = TextAnchor.MiddleCenter };
            if (t < ShutRiot)
            {
                for (int i = 0; i < 6; i++) GUI.Label(new Rect((i * 197) % (VW - 260), (i * 131) % (VH - 60), 260, 60), "(ﾟДﾟ)⌇ᛟ⟟(ﾟДﾟ)", faceStyle);
                return;
            }
            if (t < ShutOff)
            {
                float p = (t - ShutRiot) / (ShutOff - ShutRiot), gap = Mathf.Max(3, H * (1 - p));
                GUI.DrawTexture(new Rect(-Bezel, -Bezel, W, (H - gap) / 2), cover);
                GUI.DrawTexture(new Rect(-Bezel, -Bezel + (H + gap) / 2, W, (H - gap) / 2), cover);
                return;
            }
            GUI.DrawTexture(new Rect(-Bezel, -Bezel, W, H), cover);
            if (t < ShutHalt)
            {
                GUI.Label(new Rect(0, VH / 2 - 90, VW, 70), "(・_・)", faceStyle);
                GUI.Label(new Rect(0, VH / 2, VW, 50), "SYSTEM HALT", big);
                return;
            }
            if (t < ShutDay)
            {
                int bars = Mathf.RoundToInt(Mathf.Clamp01((t - ShutHalt) / LoadTime) * 16);
                GUI.Label(new Rect(0, VH / 2 - 40, VW, 50), "REBOOT", big);
                GUI.Label(new Rect(0, VH / 2 + 10, VW, 40), new string('▒', bars) + new string('·', 16 - bars), big);
                return;
            }
            GUI.Label(new Rect(0, VH / 2 - 60, VW, 90), S.Ending != Ending.None ? "…" : $"{S.Day}일차", new GUIStyle(roundStyle) { fontSize = 72, alignment = TextAnchor.MiddleCenter });
        }

        void DrawNoise()
        {
            float left = noiseUntil - Time.time;
            if (left <= 0 || Event.current.type != EventType.Repaint) return;
            noise ??= new Texture2D(160, 90) { filterMode = FilterMode.Point };
            var px = new Color32[160 * 90];
            for (int i = 0; i < px.Length; i++) { byte v = (byte)UnityEngine.Random.Range(0, 256); px[i] = new Color32(v, v, v, 255); }
            noise.SetPixels32(px); noise.Apply();
            GUI.DrawTexture(new Rect(-Bezel, -Bezel, VW + Bezel * 2, VH + Bezel * 2), noise);
        }

        // ---------- 스타일 ----------

        static Color C(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

        Texture2D Tex(string hex)
        {
            if (texCache.TryGetValue(hex, out var t)) return t;
            t = new Texture2D(1, 1);
            t.SetPixel(0, 0, C(hex));
            t.Apply();
            return texCache[hex] = t;
        }

        // 볼록 테두리: 위·왼쪽 밝게, 아래·오른쪽 어둡게
        static Texture2D Bevel(string face, string light, string dark)
        {
            var t = new Texture2D(4, 4) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 4; x++)
                for (int y = 0; y < 4; y++)
                    t.SetPixel(x, y, C(x == 0 || y == 3 ? light : x == 3 || y == 0 ? dark : face));
            t.Apply();
            return t;
        }

        readonly Dictionary<string, GUIStyle> frames = new();
        GUIStyle Framed(string color)
        {
            if (frames.TryGetValue(color, out var s)) return s;
            var t = new Texture2D(40, 40) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 40; x++)
                for (int y = 0; y < 40; y++)
                    t.SetPixel(x, y, x < 4 || y < 4 || x >= 36 || y >= 36 ? C(color) : Color.clear);
            t.Apply();
            s = new GUIStyle { border = new RectOffset(4, 4, 4, 4), padding = new RectOffset(12, 12, 12, 12) };
            s.normal.background = t;
            return frames[color] = s;
        }

        static Texture2D Gradient(string a, string b)
        {
            var t = new Texture2D(1, 2) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            t.SetPixel(0, 0, C(b));
            t.SetPixel(0, 1, C(a));
            t.Apply();
            return t;
        }

        // 마우스를 올려도 모양이 바뀌지 않게 모든 상태를 normal로
        static GUIStyle Still(GUIStyle s)
        {
            foreach (var st in new[] { s.hover, s.active, s.focused, s.onNormal, s.onHover, s.onActive, s.onFocused }) { st.background = s.normal.background; st.textColor = s.normal.textColor; }
            return s;
        }

        GUIStyle Boxed(Texture2D bg, int pad = 10)
        {
            var s = new GUIStyle { font = body, fontSize = 15, border = new RectOffset(1, 1, 1, 1), padding = new RectOffset(pad, pad, pad, pad), margin = new RectOffset(4, 4, 4, 4), richText = true, wordWrap = true };
            s.normal.background = bg;
            s.normal.textColor = Color.black;
            return Still(s);
        }

        GUIStyle Button(Texture2D face, Texture2D hover, Texture2D pressed, Font f = null)
        {
            var s = new GUIStyle { font = f ?? body, fontSize = 15, richText = true, wordWrap = true, alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(1, 1, 1, 1), padding = new RectOffset(8, 8, 6, 6), margin = new RectOffset(3, 3, 3, 3) };
            s.normal.background = s.focused.background = s.onNormal.background = s.onFocused.background = face;
            s.hover.background = s.onHover.background = hover;
            s.active.background = s.onActive.background = pressed;
            foreach (var st in new[] { s.normal, s.hover, s.active, s.focused, s.onNormal, s.onHover, s.onActive, s.onFocused }) st.textColor = Color.black;
            return s;
        }

        GUIStyle Text(Font f, int size)
        {
            var s = new GUIStyle { font = f, fontSize = size, richText = true, wordWrap = true, padding = new RectOffset(2, 2, 2, 2), margin = new RectOffset(2, 2, 2, 2) };
            s.normal.textColor = Color.black;
            return Still(s);
        }

        void InitStyles()
        {
            if (btn != null) return;
            GUI.skin.font = body;
            GUI.skin.scrollView = GUIStyle.none;
            label = Text(body, 15);
            small = Text(body, 13);
            dotStyle = Text(dot, 16); dotStyle.wordWrap = false;
            roundStyle = Text(round, 30); roundStyle.wordWrap = false;
            faceStyle = Text(dot, 46); faceStyle.alignment = TextAnchor.MiddleCenter; faceStyle.wordWrap = false;

            bgDay = Gradient(Pal.BgTop, Pal.BgBottom);
            bgSmear = Gradient(Pal.SmearTop, Pal.SmearBottom);
            bgPurple = Gradient(Pal.PurpleDeep, Pal.Purple); // 의심도 50 이상 [가안]

            panel = Boxed(Bevel(Pal.WinFace, Pal.Lightest, Pal.Line), 12);
            toastStyle = Boxed(Bevel(Pal.BtnLight, Pal.Lightest, Pal.Hot), 6);
            coachStyle = Boxed(Bevel(Pal.BtnLight, Pal.Lightest, Pal.Hot), 10);
            card = Boxed(Bevel(Pal.Lightest, Pal.Lightest, Pal.Gray));
            bubble = Boxed(Bevel(Pal.Bubble, Pal.Lightest, Pal.BubbleDark));
            taskbar = Boxed(Bevel(Pal.Taskbar, Pal.Paper, Pal.BtnDark), 2);
            darkBox = Boxed(Tex(Pal.Bezel), 0);
            badge = Boxed(Bevel(Pal.Hot, Pal.Lightest, Pal.Line), 2); badge.font = dot; badge.alignment = TextAnchor.MiddleCenter;
            stampStyle = Text(round, 44); stampStyle.alignment = TextAnchor.MiddleCenter; stampStyle.wordWrap = false;
            stampStyle.border = new RectOffset(4, 4, 4, 4); stampStyle.padding = new RectOffset(10, 10, 0, 0);
            stampStyle.normal.background = Framed(Pal.Hot).normal.background;
            Still(stampStyle);
            titleStyle = Boxed(Bevel(Pal.TitleA, Pal.Lightest, Pal.TitleB), 4); // 제목줄 양 끝 네모 장식은 "■"
            errTitle = Text(dot, 14);
            errTitle.normal.background = Tex(Pal.ErrA); Still(errTitle);

            btn = Button(Bevel(Pal.BtnFace, Pal.BtnLight, Pal.BtnDark), Bevel(Pal.BtnLight, Pal.Lightest, Pal.BtnDark), Bevel(Pal.BtnPress, Pal.BtnDark, Pal.BtnLight));
            offBtn = Boxed(Bevel(Pal.Gray, Pal.Gray, Pal.Line), 6); offBtn.alignment = TextAnchor.MiddleCenter; offBtn.font = dot;
            tabOn = Button(Bevel(Pal.TitleA, Pal.Lightest, Pal.Line), Bevel(Pal.TitleA, Pal.Lightest, Pal.Line), Bevel(Pal.TitleA, Pal.Line, Pal.Lightest));
            tabOff = Button(Bevel(Pal.WinFace, Pal.Lightest, Pal.Line), Bevel(Pal.BtnLight, Pal.Lightest, Pal.Line), Bevel(Pal.BtnPress, Pal.Line, Pal.Lightest));

            foreach (var e in PartOrder)
            {
                var col = E[e].Color;
                var chip = Boxed(Bevel(col, col, Pal.Line), 3); chip.font = dot; chip.wordWrap = false;
                chips[e] = chip;
                partBtn[e] = Button(Bevel(Pal.Lightest, Pal.Lightest, col), Bevel(Pal.WinFace, Pal.Lightest, col), Bevel(col, col, Pal.Lightest), dot);
                partSel[e] = Button(Bevel(col, Pal.Lightest, Pal.Line), Bevel(col, Pal.Lightest, Pal.Line), Bevel(col, Pal.Line, Pal.Lightest), dot);
            }
        }
    }
}
