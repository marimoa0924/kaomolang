// 카오라인 화면 (스펙 v6 섹션 3): 화면 전체가 태블릿. 위 작업표시줄 | 왼쪽 State·감정 포스터 | 가운데 방 | 오른쪽 말풍선 버튼.
// 앱은 가운데 위에 창으로 뜬다 (스테이지 매니저식, 정해진 자리). 색은 32색(Pal)만, 검정은 글자에만, 깜빡임·반투명 없음.
// shortcut: IMGUI와 코드로 만든 텍스처·글자 그림뿐. 픽셀 아트가 나오면 uGUI/UI Toolkit으로 바꾸고 GameState는 그대로 쓴다.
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

        enum App { Sns = 1, Dict, Traits, Home, Alerts, Settings }

        // 32색 중 쓰는 것들 (스펙 17-1 쓰임 표)
        static class Pal
        {
            public const string Letterbox = "#DFD5F7", BgTop = "#FFE3FA", BgBottom = "#FFD3EC", SmearTop = "#F5D8F6", SmearBottom = "#EEB1F7",
                Bezel = "#CCB8F7", Lightest = "#ECFEFF", WinFace = "#E8F6FF", Line = "#CCB8F7", Gray = "#D6DAE5",
                TitleA = "#FFA9DE", TitleB = "#BAE2FC", ErrA = "#F29CFF", Purple = "#D5B7F5", PurpleDeep = "#E3D0FD",
                BtnFace = "#FFDCF2", BtnLight = "#FFE3FA", BtnDark = "#EEB1F7", BtnPress = "#FFB9DE", Room = "#FFDDF8",
                Paper = "#FFDDF8", Bubble = "#D8EFFF", BubbleDark = "#BAE2FC", Taskbar = "#FFC1F2", Glitch = "#B6FBFF",
                Hot = "#F29CFF", BarBg = "#E2F5F9", BarFollow = "#CCB8F7", BarSus = "#F29CFF", BarHeat = "#FFA4D5", Curtain = "#D5B7F5";
        }

        class Note { public string Title, Body; public float T0; }
        class Step { public string Target, Text; public Func<bool> Done, When; public bool Next; }

        static float VW = 1280;
        const float VH = 720, Bezel = 10, BarH = 40, SideW = 230, ToastW = 330, ToastH = 80, CoachW = 300;

        GameState S;
        readonly List<App> open = new();   // 뒤에 있을수록 위
        int snsTab, dictTab;                // SNS: 0 피드, 1 DM, 2 업로드 / 사전: 0 카오모지, 1 단어
        bool exploring, coolMenu;
        int target = -1, cardSel = -1, wordSel = -1;
        Emo eye = Emo.Neutral, mouth = Emo.Neutral;
        Decor decor;
        readonly Dictionary<int, (Result r, string delta, string face)> replyFx = new();
        (Result r, string delta, bool? jackpot, string scene, string face, int comments)? uploadFx;
        (Result r, Emo? mouth, string delta)? dmFx;
        string coolFx;
        int diaryPick = -1;
        Person dmWho; // DM 탭에서 연 대화방
        float hoverHeat = -1, hoverNext = -1;
        readonly Dictionary<App, Vector2> scrolls = new();

        readonly List<Note> toasts = new();
        readonly List<string> hqLog = new(), alertLog = new(); // 관제실 지시는 모행성 앱, 지시와 알림은 알림 종에 남는다
        List<Step> steps;
        int step;
        const int TutorialSteps = 9;
        readonly HashSet<string> ordersSent = new();
        int orderDay;
        readonly Dictionary<string, Rect> anchors = new();
        Vector2 origin;
        Action pending; // 버튼 동작은 다음 Update에서 실행해 IMGUI 레이아웃 불일치를 피한다

        float openingT, curtainT = -99, shutT = -99, noiseUntil = -9;
        bool openingDone, curtainSwitched = true, shutSwitched = true;
        Memory? sleepPick;
        int curtainDay;

        Font dot, body, round; // DotGothic16: 카오모지·숫자 / Gowun Dodum: 본문 / Dongle: 제목
        GUIStyle label, small, dotStyle, faceStyle, roundStyle, panel, winStyle, titleStyle, btn, bubbleBtn, card, bubble, stampStyle,
                 taskbar, toastStyle, avatar, ring, chatThem, chatMe, photo, pill, flat, inputBar, divider, unreadDot, nameStyle, coachStyle, tabOn, tabOff, badge, darkBox, paper, terminal;
        readonly Dictionary<Emo, GUIStyle> chips = new(), partBtn = new(), partSel = new();
        readonly Dictionary<string, Texture2D> texCache = new();
        Texture2D bgDay, bgSmear, bgPurple, wave, tail, noise;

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
            open.Clear(); exploring = coolMenu = false;
            replyFx.Clear(); uploadFx = null; dmFx = null; coolFx = null;
            toasts.Clear(); hqLog.Clear(); alertLog.Clear(); ordersSent.Clear(); step = 0;
            openingT = Time.time; openingDone = false;
            bool Morning1() => S.Day == 1 && S.Slot == Slot.Morning;
            steps = new List<Step>
            {
                new() { Target = "state", Text = "언어를 모르는 바보야~ 카오모지로 소통해~\n우선 배워볼까~?", Next = true },
                new() { Target = "state", Text = $"임무: {Balance.Days}일 안에 팔로워 {Balance.FollowerGoal:#,0}.\n들키지 마라. 이 태블릿은 우리가 녹화한다.", Next = true },
                new() { Target = "dm", Text = "아침 DM이다. 상대 기분에 맞는 눈을 골라\n[리액션]하라.", Done = () => S.Dm.R != null && dmFx == null },
                new() { Target = "btn_explore", Text = "[탐색]하라.", Done = () => exploring || !Morning1() },
                new() { Target = "post_0", Text = "■는 네가 못 읽는 글자다.\n이모지와 사진으로 기분을 짐작하라.", Next = true, Done = () => !Morning1(), When = () => exploring },
                new() { Target = "reply_0", Text = "💬 → 눈과 입 → [답글].", Done = () => S.Replies.Any(r => r != null) || !Morning1(), When = () => exploring && target < 0 },
                new() { Target = "close_Sns", Text = "다 답했으면 × 로 닫아라.\n닫아야 시간이 흐른다.", Done = () => !Morning1(), When = () => S.Replies.All(r => r != null) },
                new() { Target = "btn_explore", Text = "오후다. 밤까지 같은 식으로.", Next = true, Done = () => S.Day > 1 || S.Slot == Slot.Sleep },
                new() { Target = "diary", Text = "오늘 장면 하나를 골라 붙여라.\n그 장면이 내일을 돕는다.", Done = () => S.Day > 1, When = () => S.Slot == Slot.Sleep },
            };
        }

        // 관제실 = 튜토리얼: 처음 마주친 순간 코치 상자로 한 번. 하루 하나까지 (급한 것은 바로). 16-3 '짧게 설명'만
        IEnumerable<(string key, string target, string text, bool urgent, Func<bool> when)> Orders() => new (string, string, string, bool, Func<bool>)[]
        {
            ("card", "btn_upload", "맞힌 글은 소재가 된다. [업로드]에 써라.", false, () => S.On(Feature.Upload) && S.Cards.Count > 0),
            ("heat", "bar_heat", "머리가 뜨겁다. 해독 과열이 100이면 위험하다.\n잠이 조금 식혀 준다.", true, () => S.Heat >= Balance.NoiseFrom),
            ("sus", "bar_sus", "!? 의심도. 100이면 끝이다.", true, () => S.Sus > 0),
            ("home", "btn_cool", "[냉각]: 고향 주파수로 식힐 수 있다.", false, () => S.On(Feature.HomeFreq)),
            ("words", "icon_Dict", "기호 묶음이 보인다. [사전]에서 그림을 짝지어라.\n셋이 모이면 확인할 수 있다.", false, () => S.On(Feature.Words) && S.SeenWords.Count > 0),
        };

        Step Cur => step < steps.Count ? steps[step] : null;
        bool Overlay => !openingDone || !CurtainDone || !ShutDone;
        bool CoachVisible => Cur != null && !Overlay && S.Ending == Ending.None && (Cur.When?.Invoke() ?? true);

        void Update()
        {
            S.Tutorial = step < TutorialSteps;
            if (pending != null) { var a = pending; pending = null; a(); }
            while (Cur?.Done?.Invoke() == true) step++;
            if (Cur == null && !Overlay && S.Ending == Ending.None
                && Orders().FirstOrDefault(o => !ordersSent.Contains(o.key) && (o.urgent || orderDay != S.Day) && o.when()) is { key: not null } o)
            {
                ordersSent.Add(o.key);
                if (!o.urgent) orderDay = S.Day;
                steps.Add(new Step { Target = o.target, Text = o.text, Next = true });
            }
            if (CoachVisible && (hqLog.Count == 0 || hqLog[hqLog.Count - 1] != Cur.Text)) { hqLog.Add(Cur.Text); alertLog.Add("📡 " + Cur.Text); }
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
            open.Clear(); exploring = coolMenu = false; // 날이 바뀌면 열린 창은 모두 닫힌다
            replyFx.Clear(); uploadFx = null; dmFx = null; coolFx = null; diaryPick = -1; target = -1; cardSel = -1; dmWho = null;
            eye = mouth = Emo.Neutral; decor = null;
            if (Growth.TryGetValue(S.Day, out var g)) Toast("★ 성장", $"{g.stamp}  {g.what}");
        }

        void Toast(string title, string body)
        {
            toasts.Add(new Note { Title = title, Body = body, T0 = Time.time });
            alertLog.Add($"{title}  {body}");
        }

        void OnGUI()
        {
            InitStyles();
            if (Event.current.type == EventType.Repaint) { hoverHeat = hoverNext; hoverNext = -1; }
            if (Overlay && Event.current.type == EventType.MouseDown)
            {
                if (!openingDone && OpeningTyped) openingDone = true; // 오프닝은 다 찍히고 누르면 끝
                Event.current.Use(); // 막·셧다운 중엔 아무것도 못 누른다
            }
            // 화면 바깥 여백 없이 태블릿이 꽉 찬다: 높이에 맞추고 남는 가로는 태블릿을 넓힌다
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Tex(Pal.Letterbox));
            float k = Mathf.Min(Screen.height / (VH + Bezel * 2), Screen.width / (1280 + Bezel * 2));
            VW = Screen.width / k - Bezel * 2;
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - VW * k) / 2, (Screen.height - VH * k) / 2, 0), Quaternion.identity, new Vector3(k, k, 1));

            // 상태별 화면 색: 정상 핑크 8비트 / 의심도 50+ 보라 [가안] / 과열 70+ 번짐
            GUI.DrawTexture(new Rect(0, 0, VW, VH), S.Sus >= 50 ? bgPurple : S.Heat >= Balance.NoiseFrom || S.BrokeDown ? bgSmear : bgDay);
            DrawTaskbar();
            DrawState();
            DrawPoster();
            DrawButtons();
            DrawRoom();
            GUI.Box(new Rect(-Bezel, -Bezel, VW + Bezel * 2, VH + Bezel * 2), GUIContent.none, Framed(Pal.Bezel, 10));

            foreach (var a in open.ToList())
                GUI.Window((int)a, WinRect(a), _ => DrawWin(a), GUIContent.none, winStyle);
            DrawToasts();
            if (CoachVisible) DrawCoach();
            DrawCurtain();
            DrawShutdown();
            DrawOpening();
            DrawNoise();
        }

        // ---------- 공통 ----------

        Rect Room => new(SideW + 20, BarH + 10, VW - SideW * 2 - 40, VH - BarH - 20);

        // 앱 창은 가운데 위 정해진 자리. SNS와 사전은 나란히 놓여도 화면이 꽉 차지 않는다
        Rect WinRect(App a)
        {
            var r = Room;
            float h = r.height - 20;
            return a switch
            {
                App.Sns => new Rect(r.x - 6, r.y + 10, 470, h),
                App.Dict => new Rect(r.xMax - 384, r.y + 30, 390, h - 40),
                _ => new Rect(r.center.x - 210, r.y + 50, 420, h - 80),
            };
        }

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

        // 못 하는 버튼도 회색으로 칠하지 않는다. 그대로 두고, 누르면 이유를 보여 준다
        bool Btn(string t, Action act, bool on = true, GUIStyle st = null, params GUILayoutOption[] o)
        {
            if (!GUILayout.Button(t, st ?? btn, o)) return false;
            if (on) pending = act; else Toast("!", "지금은 못 한다");
            return on;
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

        // 제목줄: 양 끝 작은 네모 장식
        void TitleBar(string title, Action onClose, string key = null)
        {
            GUILayout.BeginHorizontal(titleStyle);
            GUILayout.Label("▪ " + title, dotStyle);
            GUILayout.FlexibleSpace();
            if (onClose != null) { Btn("×", onClose, true, btn, GUILayout.Width(28)); if (key != null) Mark(key); }
            GUILayout.Label("▪", dotStyle, GUILayout.Width(12));
            GUILayout.EndHorizontal();
        }

        // ---------- 작업표시줄: 왼쪽 앱 넷, 오른쪽 DAY·시간대·알림 종 ----------

        static string AppName(App a) => a switch { App.Sns => "SNS", App.Dict => "사전", App.Traits => "특성", App.Home => "모행성", App.Alerts => "알림", _ => "설정" };
        static string AppIcon(App a) => a switch { App.Sns => "♥", App.Dict => "Aa", App.Traits => "🎓", App.Home => "📡", App.Alerts => "🔔", _ => "⚙" };

        void DrawTaskbar()
        {
            Area(new Rect(0, 0, VW, BarH), taskbar);
            GUILayout.BeginHorizontal();
            foreach (var a in new[] { App.Sns, App.Dict, App.Traits, App.Home })
            {
                GUILayout.BeginVertical(GUILayout.Width(96));
                Btn($"{AppIcon(a)} {AppName(a)}", () => Toggle(a), true, tabOff, GUILayout.Height(28));
                Mark($"icon_{a}");
                var r = GUILayoutUtility.GetLastRect();
                if (open.Contains(a)) GUI.DrawTexture(new Rect(r.x + 8, r.yMax, r.width - 16, 3), Tex(Pal.Hot)); // 열린 앱 표시
                GUILayout.EndVertical();
            }
            GUILayout.FlexibleSpace();
            string slot = S.Slot switch { Slot.Morning => "오전", Slot.Afternoon => "오후", _ => "밤" };
            GUILayout.Label($"DAY {S.Day:00}  {slot}", new GUIStyle(dotStyle) { fontSize = 20 });
            Btn("🔔", () => Toggle(App.Alerts), true, tabOff, GUILayout.Width(40), GUILayout.Height(28));
            Btn("⚙", () => Toggle(App.Settings), true, tabOff, GUILayout.Width(40), GUILayout.Height(28));
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // 같은 아이콘을 한 번 더 누르면 닫힌다
        void Toggle(App a)
        {
            if (open.Contains(a)) { Close(a); return; }
            open.Add(a);
            scrolls[a] = Vector2.zero;
            if (a == App.Sns && !exploring) snsTab = S.Dm.R == null ? 1 : 0;
        }

        void OpenSns(int tab)
        {
            if (!open.Contains(App.Sns)) open.Add(App.Sns);
            open.Remove(App.Sns); open.Add(App.Sns); // 맨 위로
            snsTab = tab; scrolls[App.Sns] = Vector2.zero; target = -1; dmWho = null;
        }

        // 탐색·업로드 중인 SNS를 닫으면 행동이 끝나고 시간이 흐른다
        void Close(App a)
        {
            if (a == App.Sns)
            {
                if (S.Busy) S.EndAction();
                exploring = false; replyFx.Clear(); uploadFx = null; target = -1; cardSel = -1;
            }
            open.Remove(a);
        }

        void DrawWin(App a)
        {
            origin = WinRect(a).position;
            TitleBar(AppName(a), () => Close(a), $"close_{a}");
            if (a == App.Sns) SnsHeader();
            scrolls[a] = GUILayout.BeginScrollView(scrolls.TryGetValue(a, out var sc) ? sc : Vector2.zero); // 세로만
            switch (a)
            {
                case App.Sns: DrawSns(); break;
                case App.Dict: DrawDict(); break;
                case App.Traits: DrawTraits(); break;
                case App.Home: foreach (var m in Enumerable.Reverse(hqLog)) GUILayout.Label($"> {m}", bubble); break;
                case App.Alerts: foreach (var m in Enumerable.Reverse(alertLog)) GUILayout.Label(m, card); break;
                case App.Settings: DrawSettings(); break;
            }
            GUILayout.EndScrollView();
            if (a == App.Sns && !exploring && snsTab != 2) SnsNav();
            // [가안] 창 위에 걸터앉은 버섯 괴생물
            if (a == App.Sns || a == App.Dict) GUI.Label(new Rect(WinRect(a).width - 90, 2, 60, 24), "🍄(･ω･)", dotStyle);
        }

        // ---------- 왼쪽: State 창 + 감정 포스터 ----------

        void DrawState()
        {
            Area(new Rect(10, BarH + 10, SideW, 400), panel);
            TitleBar("State", null);
            GUILayout.Label(S.LastFace ?? "(・_・)", faceStyle, GUILayout.Height(64)); // 초상
            Mark("state");
            Bar("bar_f", "팔로워 ♥", S.Followers, Balance.FollowerGoal, Pal.BarFollow, -1);
            Bar("bar_sus", "의심도 !?", S.Sus, 100, Pal.BarSus, -1);
            Bar("bar_heat", "해독 과열 ~", S.Heat, S.HeatMax, Pal.BarHeat, hoverHeat);
            GUILayout.BeginHorizontal();
            GUILayout.Label("🌐", new GUIStyle(dotStyle) { fontSize = 34 });
            GUILayout.Label($"⚑ 정복 {Mathf.RoundToInt(S.Conquest * 100)}%", badge); // 깃발 태그
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void Bar(string key, string name, float v, float max, string color, float preview)
        {
            GUILayout.Label(preview >= 0 ? $"{name}  {v:0} → {Mathf.Clamp(preview, 0, max):0} / {max:0}" : $"{name}  {v:#,0} / {max:#,0}", small);
            var r = GUILayoutUtility.GetRect(SideW - 30, 12);
            GUI.DrawTexture(r, Tex(Pal.BarBg));
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(v / max), r.height), Tex(color));
            if (preview >= 0) GUI.DrawTexture(new Rect(r.x + r.width * Mathf.Clamp01(preview / max) - 1, r.y - 2, 3, r.height + 4), Tex(Pal.Hot));
            Mark(key);
        }

        // 바탕화면 감정 포스터: 이름·색·모양·대표 얼굴. 기능 없음
        void DrawPoster()
        {
            Area(new Rect(10, BarH + 420, SideW, VH - BarH - 430), paper);
            foreach (var e in PartOrder) GUILayout.Label($"{E[e].Shape} {E[e].Name}  {Face(e, e)}", chips[e]);
            GUILayout.EndArea();
        }

        // ---------- 오른쪽: 말풍선 버튼 (아이콘 + 라벨 띠 + 말랑 SD 장면) ----------

        void DrawButtons()
        {
            Area(new Rect(VW - SideW - 10, BarH + 10, SideW, VH - BarH - 20), GUIStyle.none);
            string why = S.Dm.R == null ? "✉ DM 먼저" : S.SpecialNow ? "★ 선물 먼저" : S.Busy ? "창을 닫아야 시간이 흐른다" : S.Slot == Slot.Sleep ? "zZ 잘 시간" : coolMenu ? "냉각 중" : null;
            bool can = S.CanAct && !coolMenu;
            BigBtn("🔍", "탐색", "말랑 (・ω・)🔍 ～", "btn_explore", can, why, () => { exploring = true; OpenSns(0); }, S.HeatPerAct);
            if (S.On(Feature.Upload))
                BigBtn("📷", "업로드", $"말랑 (・ω・)📷  소재 {S.Cards.Count}", "btn_upload", can && S.Cards.Count > 0, why ?? "소재 카드 0", () => { cardSel = 0; OpenSns(2); }, Balance.HeatAct);
            if (S.On(Feature.HomeFreq) || S.On(Feature.FastCool))
                BigBtn("❄", "냉각", "말랑 (－ω－) Zzz", "btn_cool", S.Dm.R != null && S.Ending == Ending.None && S.Slot != Slot.Sleep && !S.Busy, why, () => coolMenu = true, -1);
            GUILayout.EndArea();
        }

        void BigBtn(string icon, string name, string scene, string key, bool on, string why, Action act, float heat)
        {
            if (GUILayout.Button($"<size=30>{icon}</size>\n<size=22><b>{name}</b></size>\n{scene}", bubbleBtn, GUILayout.Height(132)))
                if (on) pending = act; else Toast("!", why ?? "지금은 못 한다");
            if (on && heat > 0) HoverHeat(heat);
            Mark(key);
            var r = GUILayoutUtility.GetLastRect();
            GUI.DrawTexture(new Rect(r.x + 26, r.yMax - 2, 18, 12), tail); // 말풍선 꼬리
            if (!on && why != null) GUI.Label(new Rect(r.xMax - 128, r.y - 6, 132, 22), why, badge); // 회색 대신 배지
            GUILayout.Space(22);
        }

        // ---------- 가운데: 주인공의 방. 기본 / 일반 이벤트(DM) / 특수 이벤트 ----------

        void DrawRoom()
        {
            var r = Room;
            Area(r, S.Sus >= 50 ? Framed(Pal.Purple, 4) : panel);
            if (S.Ending != Ending.None && CurtainDone && ShutDone) DrawEnding();
            else if (S.SpecialNow) DrawSpecial(S.Special.Value.who, S.Special.Value.lv);
            else if (S.Dm.R == null || dmFx != null) DrawDm();
            else if (coolMenu || coolFx != null) DrawCool();
            else if (S.Slot == Slot.Sleep) DrawDiary();
            else DrawIdle();
            GUILayout.EndArea();
            // 과열 70+: 화면이 찢어진 줄무늬로 덮인다 (움직이지 않는다)
            if (S.Heat >= Balance.NoiseFrom || S.BrokeDown)
                for (int i = 0; i < 6; i++)
                    GUI.DrawTexture(new Rect(r.x + (i * 53 + S.Day * 17) % 120, r.y + 40 + i * (r.height - 80) / 6 + (i * 29 % 30), r.width - 140, 3 + i % 3 * 2), Tex(i % 2 == 0 ? Pal.Glitch : Pal.Hot));
        }

        // 기본: 네 모서리 촬영 프레임, 오른쪽 위 REC, 배터리. 과열이 오를수록 외계인처럼, 의심이 높으면 어그로 차림
        void DrawIdle()
        {
            var r = Room;
            foreach (var (x, y) in new[] { (12f, 12f), (r.width - 52, 12f), (12f, r.height - 52), (r.width - 52, r.height - 52) })
            {
                GUI.DrawTexture(new Rect(x + (x > 20 ? 36 : 0), y, 4, 40), Tex(Pal.Line));
                GUI.DrawTexture(new Rect(x, y + (y > 20 ? 36 : 0), 40, 4), Tex(Pal.Line));
            }
            GUILayout.BeginHorizontal();
            int bat = Mathf.Clamp(4 - (int)(S.Heat / 25), 0, 4);
            GUILayout.Space(40);
            GUILayout.Label(new string('▮', bat) + new string('▯', 4 - bat), dotStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label("● REC", dotStyle);
            GUILayout.Space(40);
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.Label(Hero(), new GUIStyle(faceStyle) { fontSize = 72 });
            GUILayout.Label(S.Sus >= 50 ? "✚ ▓ 마스크 ▓ ✚\n♥̶ 꾸맨 하트" : "◎ ☆ □\n소매 ∩∩ 루즈삭스", new GUIStyle(faceStyle) { fontSize = 22 });
            GUILayout.FlexibleSpace();
        }

        // 주인공 얼굴: 머리 다발(사실 눈) + 과열에 따라 촉수·글리치
        string Hero()
        {
            string face = S.Heat < 40 ? "(・_・)" : S.Heat < 70 ? "(・_・;)" : S.Heat < 100 ? "ζ(ﾟ_ﾟ;)ζ" : "ζζ(ﾟДﾟ)ζζ";
            if (S.BrokeDown) face = "ζ" + face.Replace('・', '▒') + "ζ";
            return "◉ ◉\n" + face;
        }

        // 일반 이벤트: 메신저 대화방. 위 상대 머리줄, 말풍선(상대 왼쪽 · 나 오른쪽), 아래 카오모지 키보드 + 입력줄
        void DrawDm()
        {
            var d = S.Dm;
            ChatHeader(d.Who, null);
            GUILayout.FlexibleSpace();
            Thread(d.Who, 2);
            GUILayout.Label("오늘", new GUIStyle(small) { alignment = TextAnchor.MiddleCenter });
            if (S.On(Feature.Typing) && d.R == null) Them(d.Who, new string('•', d.Msg.Strength)); // 입력 중 점 = 감정 세기. 깜빡이지 않는다
            Them(d.Who, DmText(d), "dm");
            if (dmFx is { } fx)
            {
                Me(d.Reply, "읽음");
                Stamp(fx.r, fx.delta);
                if (fx.mouth is { } m) GUILayout.Label($"입 획득  {E[m].Mouth}", chips[m]);
                Btn("계속 ▶", () => dmFx = null, true, pill);
                return;
            }
            Builder();
            InputBar(() =>
            {
                var res = S.AnswerDm(eye, mouth);
                dmFx = (res.r, res.mouth, Fmt(res.d));
                eye = mouth = Emo.Neutral;
            }, Balance.HeatAct, "보내기");
        }

        void Hearts(Person p)
        {
            int lv = S.Level.GetValueOrDefault(p.Id), h = S.Hearts.GetValueOrDefault(p.Id);
            string partial = lv < 3 ? $" {h}/{Balance.AffNeed[lv]}" : "";
            GUILayout.Label($"{p.Icon}  {new string('♥', lv)}{new string('♡', 3 - lv)}{partial}", dotStyle);
        }

        // 특수 이벤트: 위쪽이 물결로 바뀌고 SD 캐릭터, 아래에 선지 둘. 보상은 장식
        void DrawSpecial(Person p, int lv)
        {
            GUI.DrawTexture(new Rect(0, 0, Room.width, 60), wave);
            GUILayout.Space(70);
            GUILayout.Label($"✦ {p.Icon} ♥{lv} ✦\n(＾ω＾)ノ", new GUIStyle(faceStyle) { fontSize = 44 });
            GUILayout.Label(p.Special, new GUIStyle(label) { fontSize = 20, alignment = TextAnchor.MiddleCenter });
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            for (int k = 0; k < p.Gifts.Length; k++) { int kk = k; Btn($"{Face(Emo.Neutral, Emo.Neutral, p.Gifts[k])}\n{p.Gifts[k].Name}", () => S.ChooseGift(kk), true, bubbleBtn, GUILayout.Height(90)); }
            GUILayout.EndHorizontal();
        }

        // ---------- 냉각 ----------

        void DrawCool()
        {
            TitleBar("❄ 냉각", coolFx != null ? null : () => coolMenu = false, "close_cool");
            GUILayout.FlexibleSpace();
            if (coolFx != null)
            {
                GUILayout.Label("📡 ∿∿∿∿∿  (－ω－)", new GUIStyle(faceStyle) { fontSize = 40 });
                GUILayout.Label(coolFx, new GUIStyle(dotStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 22 });
                Btn("▶", () => { coolFx = null; S.EndAction(); });
                GUILayout.FlexibleSpace();
                return;
            }
            if (S.On(Feature.HomeFreq))
            {
                Btn($"📡 고향 주파수\n~{Balance.HomeFreq - S.CoolBonus:0}  · 이 시간대 피드를 못 본다", () => { coolMenu = false; coolFx = Fmt(S.CoolHome()); }, S.CanAct, bubbleBtn, GUILayout.Height(80));
                HoverHeat(Balance.HomeFreq - S.CoolBonus);
            }
            if (S.On(Feature.FastCool))
            {
                Btn($"🧊 급성 냉각\n~{Balance.FastCool - S.CoolBonus:0}  · 오늘 기억 하나가 지워진다{(S.FastCoolRisky ? "  · !?+10" : "")}",
                    () => { coolMenu = false; Toast("🧊 급성 냉각", Fmt(S.CoolFast())); }, !S.FastCoolUsed, bubbleBtn, GUILayout.Height(80));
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
            GUILayout.BeginVertical(paper);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            for (int i = 0; i < S.Scenes.Count; i++)
            {
                int ii = i;
                Btn($"<size=34>{Sticker(S.Scenes[i])}</size>", () => diaryPick = ii, true, diaryPick == i ? tabOn : card, GUILayout.Width(110), GUILayout.Height(100));
            }
            for (int i = 0; i < S.Erased; i++) GUILayout.Label("", darkBox, GUILayout.Width(110), GUILayout.Height(100)); // 지워진 기억
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Mark("diary");
            if (Growth.TryGetValue(S.Day, out var g)) GUILayout.Label($"도장  {g.stamp}", new GUIStyle(stampStyle) { fontSize = 30 });
            GUILayout.FlexibleSpace();
            GUILayout.EndVertical();
            Btn("zZ", () =>
            {
                sleepPick = diaryPick >= 0 ? S.Scenes[diaryPick] : null;
                curtainT = Time.time; curtainSwitched = false; curtainDay = S.Day;
            }, S.Scenes.Count == 0 || diaryPick >= 0);
        }

        // ---------- SNS: 피드(타임라인) · DM(받은 메시지함 → 대화방) · 새 게시물 ----------

        const string MyHandle = "◉_◉", MyIcon = "◉◉";

        void SnsHeader()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("kaoline", new GUIStyle(roundStyle) { fontSize = 34 });
            GUILayout.FlexibleSpace();
            if (exploring) GUILayout.Label($"탐색 중  답글 {S.Replies.Count(r => r != null)}/{S.Feed.Count}", small);
            GUILayout.EndHorizontal();
        }

        // 아래 탭 막대
        void SnsNav()
        {
            GUILayout.Box(GUIContent.none, divider);
            GUILayout.BeginHorizontal();
            Btn(snsTab == 0 ? "■ 🏠 홈" : "🏠 홈", () => { snsTab = 0; dmWho = null; }, true, flat);
            bool unread = S.Dm.R == null;
            Btn((snsTab == 1 ? "■ " : "") + (unread ? "✉ DM ●" : "✉ DM"), () => { snsTab = 1; dmWho = null; }, true, flat);
            GUILayout.EndHorizontal();
        }

        void DrawSns()
        {
            if (snsTab == 2) { DrawUpload(); return; }
            if (snsTab == 1) { DrawDmTab(); return; }
            if (!exploring) DrawStories();
            for (int i = 0; i < S.Feed.Count; i++) DrawPost(i);
        }

        // 위쪽 동그라미 줄: 만난 사람들. 누르면 대화방
        void DrawStories()
        {
            GUILayout.BeginHorizontal();
            foreach (var p in People.Where(p => S.Day >= p.Day))
            {
                GUILayout.BeginVertical(GUILayout.Width(64));
                GUILayout.BeginVertical(ring, GUILayout.Width(52));
                Avatar(p.Icon, 44);
                GUILayout.EndVertical();
                GUILayout.Label(p.Name, new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip });
                GUILayout.EndVertical();
                var pp = p;
                if (GUI.Button(GUILayoutUtility.GetLastRect(), GUIContent.none, GUIStyle.none)) pending = () => { snsTab = 1; dmWho = pp; };
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Box(GUIContent.none, divider);
        }

        void Avatar(string glyph, float size) => GUILayout.Label(glyph, avatar, GUILayout.Width(size), GUILayout.Height(size));

        // 타임라인 글: 프로필 | 이름 · 시간 / 본문 / 사진 / 답글·공유·좋아요·조회수
        void DrawPost(int i)
        {
            var p = S.Feed[i];
            string name = S.Conquest >= 0.9f && !p.Holdout ? CrowdFace(i) : Handle(p);
            int h = p.Id.Sum(c => c);
            bool done = replyFx.TryGetValue(i, out var fx);
            GUILayout.BeginHorizontal();
            Avatar(name.Split(' ').Last(), 40);
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, nameStyle);
            GUILayout.Label($"· {(i + 1) * 7}분", small);
            GUILayout.FlexibleSpace();
            if (S.On(Feature.Typing) && S.Replies[i] == null) GUILayout.Label(new string('•', Math.Min(3, p.Answers.Length + (p.WantsCreepy ? 2 : 0) + (p.Text.Count(c => c == '!') > 1 ? 1 : 0))), dotStyle);
            if (p.Mention) GUILayout.Label("@나", badge);
            GUILayout.EndHorizontal();
            GUILayout.Label(Censor(p.Text, h, 0, p.Holdout), new GUIStyle(label) { fontSize = 18 });
            Mark($"post_{i}");
            GUILayout.Label($"🖼  {p.Clue}", photo, GUILayout.Height(76));
            GUILayout.BeginHorizontal();
            Btn($"💬 {h % 9 + (done ? 1 : 0)}", () => { target = i; eye = mouth = Emo.Neutral; }, exploring && S.Replies[i] == null && target != i, flat, GUILayout.Width(64));
            Mark($"reply_{i}");
            GUILayout.Label($"🔁 {h % 13}", small);
            GUILayout.Label($"♥ {h % 97 + 4 + (done ? 1 : 0)}", small);
            GUILayout.Label($"📊 {h * 7 % 900 + 100}", small);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (done)
            {
                // 내 답글이 글 아래 이어진다
                GUILayout.BeginHorizontal();
                GUILayout.Label("↳", small, GUILayout.Width(16));
                Avatar(MyIcon, 26);
                GUILayout.Label(MyHandle, nameStyle);
                GUILayout.Label(fx.face, chatMe);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                Stamp(fx.r, fx.delta);
            }
            else if (target == i)
            {
                GUILayout.Label($"↳ {name} 님에게 답글", small);
                Builder();
                InputBar(() => SendReply(i), S.HeatPerAct, "답글");
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Box(GUIContent.none, divider);
        }

        void SendReply(int i)
        {
            var face = Face(eye, mouth);
            var (r, d, syn) = S.Reply(i, eye, mouth);
            replyFx[i] = (r, Fmt(d), face);
            if (syn != null) Toast("★ 시너지", $"{syn.Name}  {Face(syn.Eye, syn.Mouth)}");
            target = -1; eye = mouth = Emo.Neutral;
        }

        // ---------- DM: 받은 메시지함 → 대화방 ----------

        string DmText(DmLog d) => d.Who.Kaomoji ? d.Msg.Text : Censor(d.Msg.Text, d.Msg.Text.Length * 13, d.Who.Foreign ? 3 : 0);

        void DrawDmTab()
        {
            if (dmWho != null)
            {
                ChatHeader(dmWho, () => dmWho = null);
                Thread(dmWho, 99);
                if (S.Dm.Who == dmWho && S.Dm.R == null) { Them(dmWho, DmText(S.Dm)); GUILayout.Label("답장은 가운데 화면에서", small); }
                return;
            }
            GUILayout.Label("메시지", nameStyle);
            foreach (var p in People.Where(p => S.Day >= p.Day))
            {
                var last = S.DmHistory.LastOrDefault(x => x.Who == p);
                bool unread = S.Dm.Who == p && S.Dm.R == null;
                GUILayout.BeginHorizontal();
                Avatar(p.Icon, 44);
                GUILayout.BeginVertical();
                GUILayout.Label(p.Name, nameStyle);
                GUILayout.Label(unread ? "새 메시지" : last != null ? $"나: {last.Reply}" : "", small);
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                if (unread) GUILayout.Box(GUIContent.none, unreadDot, GUILayout.Width(12), GUILayout.Height(12));
                GUILayout.EndHorizontal();
                var pp = p;
                if (GUI.Button(GUILayoutUtility.GetLastRect(), GUIContent.none, GUIStyle.none)) pending = () => dmWho = pp;
                GUILayout.Box(GUIContent.none, divider);
            }
        }

        void ChatHeader(Person p, Action back)
        {
            GUILayout.BeginHorizontal();
            if (back != null) Btn("←", back, true, flat, GUILayout.Width(32));
            Avatar(p.Icon, 36);
            GUILayout.BeginVertical();
            GUILayout.Label(p.Name, nameStyle);
            GUILayout.Label("활동 중", small);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            Hearts(p);
            GUILayout.EndHorizontal();
            GUILayout.Box(GUIContent.none, divider);
        }

        // 지난 대화 max개 (오늘 DM은 빼고)
        void Thread(Person p, int max)
        {
            foreach (var x in S.DmHistory.Where(x => x.Who == p && x != S.Dm).Reverse().Take(max).Reverse())
            {
                Them(p, DmText(x));
                Me(x.Reply, null);
            }
        }

        void Them(Person p, string text, string mark = null)
        {
            GUILayout.BeginHorizontal();
            Avatar(p.Icon, 28);
            GUILayout.Label(text, chatThem, GUILayout.MaxWidth(300));
            if (mark != null) Mark(mark);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        void Me(string face, string seen)
        {
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.Label(face, chatMe);
            GUILayout.EndHorizontal();
            if (seen != null) GUILayout.Label(seen, new GUIStyle(small) { alignment = TextAnchor.MiddleRight });
        }

        // ---------- 새 게시물 → 올린 게시물 ----------

        void DrawUpload()
        {
            if (uploadFx is { } u)
            {
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(ring, GUILayout.Width(38));
                Avatar(MyIcon, 30);
                GUILayout.EndVertical();
                GUILayout.Label(MyHandle, nameStyle);
                GUILayout.FlexibleSpace();
                GUILayout.Label("···", dotStyle);
                GUILayout.EndHorizontal();
                GUILayout.Label($"🖼\n{u.scene}", photo, GUILayout.Height(200));
                GUILayout.BeginHorizontal();
                GUILayout.Label("♥  💬  ✈", new GUIStyle(dotStyle) { fontSize = 22 });
                GUILayout.FlexibleSpace();
                GUILayout.Label("🔖", new GUIStyle(dotStyle) { fontSize = 22 });
                GUILayout.EndHorizontal();
                Stamp(u.r, u.delta + (u.jackpot == true ? "  ★×2" : ""));
                GUILayout.Label($"좋아요 {S.Followers / 3 + 7:#,0}개", nameStyle); // 팔로워에 비례
                GUILayout.Label($"{MyHandle}  {u.face}" + (u.jackpot != null ? "  ⌇ᛟ⟟⌇ᚱ" : ""), dotStyle); // 과열: 외계어가 섞인다
                GUILayout.Label($"댓글 {u.comments}개 모두 보기", small);
                for (int c = 0; c < u.comments; c++)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(Handle(Pool[(c * 37 + S.Day) % Pool.Count]), nameStyle);
                    GUILayout.Label(Censor(Pool[(c * 53 + S.Day) % Pool.Count].Text, c * 31, 0), small);
                    GUILayout.EndHorizontal();
                }
                return;
            }
            if (S.Cards.Count == 0) return;
            cardSel = Mathf.Clamp(cardSel, 0, S.Cards.Count - 1);
            GUILayout.Label("새 게시물", nameStyle);
            GUILayout.Label($"🖼\n{S.Cards[cardSel].Scene}", photo, GUILayout.Height(170));
            GUILayout.BeginHorizontal(); // 아래 사진 고르기 줄
            for (int k = 0; k < S.Cards.Count; k++) { int kk = k; Btn($"🖼\n{S.Cards[k].Scene}", () => cardSel = kk, true, cardSel == k ? tabOn : tabOff, GUILayout.Height(60)); }
            GUILayout.EndHorizontal();
            if (S.Decors.Count > 0)
            {
                GUILayout.BeginHorizontal();
                foreach (var dc in S.Decors.Distinct()) { var dd = dc; Btn($"{dc.L}{dc.R} {dc.Name}", () => decor = decor == dd ? null : dd, true, decor == dc ? tabOn : tabOff); }
                GUILayout.EndHorizontal();
            }
            if (S.Overheated) GUILayout.Label("~ 과열: 외계어가 섞인다", badge);
            Builder();
            InputBar(() =>
            {
                var c = S.Cards[cardSel];
                var face = Face(eye, mouth, decor);
                var (r, d, jackpot) = S.Upload(cardSel, eye, mouth, decor);
                uploadFx = (r, Fmt(d), jackpot, c.Scene, face, Math.Min(12, 2 + S.Day % 4 + S.Followers / 800));
                eye = mouth = Emo.Neutral; decor = null;
            }, Balance.HeatAct, "공유");
        }

        // ---------- 카오모지 키보드 (DM, 답글, 게시물 공용). 눈이 감정을 정한다 ----------

        void Builder()
        {
            GUILayout.BeginVertical(card);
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
                else GUILayout.Label("?", partBtn[e]); // 아직 못 얻은 입
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        // 입력줄: 조립 중인 얼굴 + 둥근 보내기 버튼
        void InputBar(Action send, float heat, string sendLabel)
        {
            GUILayout.BeginHorizontal(inputBar);
            Avatar(MyIcon, 28);
            GUILayout.Label(Face(eye, mouth, decor), new GUIStyle(dotStyle) { fontSize = 24 });
            GUILayout.FlexibleSpace();
            Btn(sendLabel, send, true, pill, GUILayout.Width(84));
            HoverHeat(heat);
            GUILayout.EndHorizontal();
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

        // ---------- 사전 · 특성 · 설정 ----------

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
                    Btn($"{Words[i].Glyph}\n{guess}", () => wordSel = wordSel == ii ? -1 : ii, !S.KnownWords.Contains(i), wordSel == i ? tabOn : tabOff, GUILayout.Width(100), GUILayout.Height(60));
                }
                int pg = page;
                if (S.PageReady(page) && !S.KnownWords.Contains(page * PageSize))
                    Btn("확인", () => Toast("사전", S.CheckPage(pg) ? "✔ 잉크로 확정" : "✘ 하나 이상 틀렸다"), true, btn, GUILayout.Width(60));
                GUILayout.EndHorizontal();
            }
            if (wordSel < 0) return;
            for (int row = 0; row < Words.Length; row += 6)
            {
                GUILayout.BeginHorizontal(); // 가로 스크롤 없이 두 줄로
                for (int k = row; k < row + 6; k++) { int kk = k; Btn(Words[k].Pic, () => { S.Guess[wordSel] = kk; wordSel = -1; }, true, tabOff); }
                GUILayout.EndHorizontal();
            }
        }

        // 특성: 학사모 쓴 말랑. 앞으로 얻을 성장은 보여 주지 않는다
        void DrawTraits()
        {
            GUILayout.Label("🎓\n(・ω・)", new GUIStyle(faceStyle) { fontSize = 30 });
            foreach (var g in Growth.Where(g => S.Day >= g.Key)) GUILayout.Label($"{g.Value.stamp}   {g.Value.what}", card);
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

        // ---------- 코치 상자: 대상 아래 → 위 → 오른쪽 → 왼쪽. 대상·화면 밖·다른 창을 피하고 늘 맨 위 ----------

        void DrawCoach()
        {
            if (!anchors.TryGetValue(Cur.Target, out var t)) return;
            float h = 96;
            var wins = open.Select(WinRect).Where(w => !w.Overlaps(t)).ToList(); // 대상이 든 창은 빼고 피한다
            var tries = new[] { new Rect(t.x, t.yMax + 8, CoachW, h), new Rect(t.x, t.y - h - 8, CoachW, h), new Rect(t.xMax + 8, t.y, CoachW, h), new Rect(t.x - CoachW - 8, t.y, CoachW, h) };
            bool Fits(Rect c) => c.x >= 0 && c.y >= BarH && c.xMax <= VW && c.yMax <= VH;
            var r = tries.FirstOrDefault(c => Fits(c) && !wins.Any(w => w.Overlaps(c)));
            if (r.width == 0) r = tries.FirstOrDefault(Fits);
            if (r.width == 0) r = tries[0];
            GUI.Window(98, r, _ =>
            {
                origin = r.position;
                GUILayout.Label("말랑 · 관제실", dotStyle);
                GUILayout.Label(Cur.Text, small);
                if (Cur.Next) Btn("(・_・)ゞ", () => step++, true, btn, GUILayout.Width(90));
            }, GUIContent.none, coachStyle);
            GUI.BringWindowToFront(98);
            GUI.Window(97, new Rect(t.x - 4, t.y - 4, t.width + 8, t.height + 8), _ => { }, GUIContent.none, Framed(Pal.Hot, 3)); // 대상 테두리
        }

        // ---------- 연출: 오프닝, 토스트, 막, 셧다운, 노이즈 ----------

        // 오프닝: 터미널에 > 줄이 한 글자씩 → 태블릿이 켜진다. shortcut: 검은 화면 대신 가장 짙은 팔레트색(검정은 글자 전용)
        const string OpeningText = "> 수신: 모행성 관제실\n> 님은 이 행성에 배정됨.\n> 얼른 장악하셈.\n> 녹화를 시작한다. ● REC";
        bool OpeningTyped => (Time.time - openingT) * 18 >= OpeningText.Length;

        void DrawOpening()
        {
            if (openingDone) return;
            int n = Mathf.Min(OpeningText.Length, (int)((Time.time - openingT) * 18));
            GUI.Window(94, new Rect(-Bezel, -Bezel, VW + Bezel * 2, VH + Bezel * 2), _ =>
            {
                GUI.Label(new Rect(80, 120, VW - 160, VH - 240), OpeningText.Substring(0, n), terminal);
                if (OpeningTyped) GUI.Label(new Rect(80, VH - 100, VW - 160, 40), "> _ (클릭)", terminal);
            }, GUIContent.none, darkBox);
            GUI.BringWindowToFront(94);
        }

        const float ToastRise = 0.35f, ToastHold = 3.5f;

        // 오른쪽 아래에서 올라왔다가 내려간다. 제목 한 줄 + 내용
        void DrawToasts()
        {
            toasts.RemoveAll(t => Time.time - t.T0 > ToastRise * 2 + ToastHold);
            for (int i = 0; i < toasts.Count; i++)
            {
                var t = toasts[i];
                float age = Time.time - t.T0;
                float p = age < ToastRise ? age / ToastRise : age < ToastRise + ToastHold ? 1 : 1 - (age - ToastRise - ToastHold) / ToastRise;
                float y = Mathf.Lerp(VH, VH - 10 - ToastH - (toasts.Count - 1 - i) * (ToastH + 8), 1 - (1 - p) * (1 - p));
                GUI.Window(200 + i, new Rect(VW - ToastW - 12, y, ToastW, ToastH), _ =>
                {
                    GUILayout.Label("▪ " + t.Title, titleStyle);
                    GUILayout.Label(t.Body, small);
                }, GUIContent.none, toastStyle);
                GUI.BringWindowToFront(200 + i);
            }
        }

        const float CurtainIn = 0.6f, CurtainEndText = 1.0f, CurtainHold = 2.0f;
        bool CurtainDone => Time.time - curtainT > CurtainIn * 2 + CurtainHold;

        void DrawCurtain()
        {
            float t = Time.time - curtainT;
            if (CurtainDone) return;
            float p = t < CurtainIn ? t / CurtainIn : t < CurtainIn + CurtainHold ? 1 : 1 - (t - CurtainIn - CurtainHold) / CurtainIn;
            GUI.Window(96, new Rect(-Bezel, -Bezel, VW + Bezel * 2, Mathf.Max(1, (VH + Bezel * 2) * p)), _ =>
            {
                if (p < 1) return;
                string line = t < CurtainIn + CurtainEndText ? $"{curtainDay}일차 종료" : S.Ending != Ending.None ? "…" : $"{S.Day}일차";
                GUI.Label(new Rect(0, VH / 2 - 50, VW, 90), line, new GUIStyle(roundStyle) { fontSize = 72, alignment = TextAnchor.MiddleCenter });
            }, GUIContent.none, Boxed(Tex(Pal.Curtain), 0));
            GUI.BringWindowToFront(96);
        }

        // 셧다운: 폭주 1초 → CRT 꺼짐 0.7초 → SYSTEM HALT 약 2.9초 → 느린 REBOOT 4초 → N일차
        const float ShutRiot = 1.0f, ShutOff = 1.7f, ShutHalt = 4.6f, LoadTime = 4.0f, ShutDay = ShutHalt + LoadTime, ShutEnd = ShutDay + 1.4f;
        bool ShutDone => Time.time - shutT > ShutEnd;

        void DrawShutdown()
        {
            float t = Time.time - shutT;
            if (ShutDone) return;
            float W = VW + Bezel * 2, H = VH + Bezel * 2;
            GUI.Window(95, new Rect(-Bezel, -Bezel, W, H), _ =>
            {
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
                    GUI.DrawTexture(new Rect(0, 0, W, (H - gap) / 2), cover);
                    GUI.DrawTexture(new Rect(0, (H + gap) / 2, W, (H - gap) / 2), cover);
                    return;
                }
                GUI.DrawTexture(new Rect(0, 0, W, H), cover);
                if (t < ShutHalt)
                {
                    GUI.Label(new Rect(0, H / 2 - 90, W, 70), "(・_・)", faceStyle);
                    GUI.Label(new Rect(0, H / 2, W, 50), "SYSTEM HALT", big);
                    return;
                }
                if (t < ShutDay)
                {
                    int bars = Mathf.RoundToInt(Mathf.Clamp01((t - ShutHalt) / LoadTime) * 16);
                    GUI.Label(new Rect(0, H / 2 - 40, W, 50), "REBOOT", big);
                    GUI.Label(new Rect(0, H / 2 + 10, W, 40), new string('▒', bars) + new string('·', 16 - bars), big);
                    return;
                }
                GUI.Label(new Rect(0, H / 2 - 60, W, 90), S.Ending != Ending.None ? "…" : $"{S.Day}일차", new GUIStyle(roundStyle) { fontSize = 72, alignment = TextAnchor.MiddleCenter });
            }, GUIContent.none, GUIStyle.none);
            GUI.BringWindowToFront(95);
        }

        void DrawNoise()
        {
            if (noiseUntil - Time.time <= 0) return;
            if (Event.current.type == EventType.Repaint)
            {
                noise ??= new Texture2D(160, 90) { filterMode = FilterMode.Point };
                var px = new Color32[160 * 90];
                for (int i = 0; i < px.Length; i++) { byte v = (byte)UnityEngine.Random.Range(0, 256); px[i] = new Color32(v, v, v, 255); }
                noise.SetPixels32(px); noise.Apply();
            }
            GUI.Window(93, new Rect(-Bezel, -Bezel, VW + Bezel * 2, VH + Bezel * 2), _ => { if (noise != null) GUI.DrawTexture(new Rect(0, 0, VW + Bezel * 2, VH + Bezel * 2), noise); }, GUIContent.none, GUIStyle.none);
            GUI.BringWindowToFront(93);
        }

        // ---------- 스타일: 모서리가 살짝 둥근 9-slice 텍스처 ----------

        static Color C(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

        Texture2D Tex(string hex)
        {
            if (texCache.TryGetValue(hex, out var t)) return t;
            t = new Texture2D(1, 1);
            t.SetPixel(0, 0, C(hex));
            t.Apply();
            return texCache[hex] = t;
        }

        // 둥근 모서리(반지름 5) + 1픽셀 테두리. 아래쪽 2픽셀은 그림자색으로 볼록하게
        static Texture2D Round(string face, string line, string shade = null, int rad = 5)
        {
            int n = Math.Max(16, rad * 2 + 2);
            var t = new Texture2D(n, n) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                {
                    int cx = Math.Max(0, Math.Max(rad - x, x - (n - 1 - rad))), cy = Math.Max(0, Math.Max(rad - y, y - (n - 1 - rad)));
                    float d = Mathf.Sqrt(cx * cx + cy * cy);
                    t.SetPixel(x, y, d > rad + 0.5f ? Color.clear : d > rad - 0.5f || x == 0 || y == 0 || x == n - 1 || y == n - 1 ? C(line) : shade != null && y <= 2 ? C(shade) : C(face));
                }
            t.Apply();
            return t;
        }

        readonly Dictionary<string, GUIStyle> frames = new();
        GUIStyle Framed(string color, int thick)
        {
            string key = color + thick;
            if (frames.TryGetValue(key, out var s)) return s;
            var t = new Texture2D(40, 40) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 40; x++)
                for (int y = 0; y < 40; y++)
                    t.SetPixel(x, y, x < thick || y < thick || x >= 40 - thick || y >= 40 - thick ? C(color) : Color.clear);
            t.Apply();
            s = new GUIStyle { border = new RectOffset(thick, thick, thick, thick), padding = new RectOffset(12, 12, 12, 12) };
            s.normal.background = t;
            return frames[key] = s;
        }

        static Texture2D Gradient(string a, string b)
        {
            var t = new Texture2D(1, 2) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            t.SetPixel(0, 0, C(b));
            t.SetPixel(0, 1, C(a));
            t.Apply();
            return t;
        }

        // 특수 이벤트 위쪽 물결
        static Texture2D Wave(string color)
        {
            var t = new Texture2D(64, 16) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            for (int x = 0; x < 64; x++)
                for (int y = 0; y < 16; y++)
                    t.SetPixel(x, y, y > 6 + 4 * Mathf.Sin(x * 2 * Mathf.PI / 32) ? C(color) : Color.clear);
            t.Apply();
            return t;
        }

        // 말풍선 꼬리 (아래로 뾰족)
        static Texture2D Tail(string face)
        {
            var t = new Texture2D(9, 6) { filterMode = FilterMode.Point };
            for (int x = 0; x < 9; x++)
                for (int y = 0; y < 6; y++)
                    t.SetPixel(x, y, x >= 5 - y && x < 4 + y ? C(face) : Color.clear);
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
            var s = new GUIStyle { font = body, fontSize = 15, border = new RectOffset(6, 6, 6, 6), padding = new RectOffset(pad, pad, pad, pad), margin = new RectOffset(4, 4, 4, 4), richText = true, wordWrap = true };
            s.normal.background = bg;
            s.normal.textColor = Color.black;
            return Still(s);
        }

        GUIStyle Button(Texture2D face, Texture2D hover, Texture2D pressed, Font f = null)
        {
            var s = new GUIStyle { font = f ?? body, fontSize = 15, richText = true, wordWrap = true, alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(6, 6, 6, 6), padding = new RectOffset(8, 8, 6, 8), margin = new RectOffset(3, 3, 3, 3) };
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
            terminal = Text(dot, 26);

            bgDay = Gradient(Pal.BgTop, Pal.BgBottom);           // 정상: 핑크
            bgSmear = Gradient(Pal.SmearTop, Pal.SmearBottom);   // 과열
            bgPurple = Gradient(Pal.PurpleDeep, Pal.Purple);     // 의심도 50 이상 [가안]
            wave = Wave(Pal.Bubble);
            tail = Tail(Pal.Bubble);

            panel = Boxed(Round(Pal.WinFace, Pal.Line, Pal.BarBg), 10);
            winStyle = Boxed(Round(Pal.WinFace, Pal.Line, Pal.BarBg), 8);
            paper = Boxed(Round(Pal.Paper, Pal.Line), 10);
            toastStyle = Boxed(Round(Pal.BtnLight, Pal.Hot), 6);
            coachStyle = Boxed(Round(Pal.BtnLight, Pal.Hot), 10);
            card = Boxed(Round(Pal.Lightest, Pal.Gray));
            bubble = Boxed(Round(Pal.Bubble, Pal.BubbleDark));
            taskbar = Boxed(Tex(Pal.Taskbar), 4); taskbar.margin = new RectOffset(0, 0, 0, 0);
            darkBox = Boxed(Tex(Pal.Bezel), 0);
            badge = Boxed(Round(Pal.Hot, Pal.Line), 2); badge.font = dot; badge.fontSize = 13; badge.alignment = TextAnchor.MiddleCenter; badge.wordWrap = false;
            stampStyle = Text(round, 44); stampStyle.alignment = TextAnchor.MiddleCenter; stampStyle.wordWrap = false;
            stampStyle.border = new RectOffset(4, 4, 4, 4); stampStyle.padding = new RectOffset(10, 10, 0, 0);
            stampStyle.normal.background = Framed(Pal.Hot, 4).normal.background;
            Still(stampStyle);
            titleStyle = Boxed(Round(Pal.TitleA, Pal.Line), 3); titleStyle.font = dot; titleStyle.margin = new RectOffset(0, 0, 0, 6);

            btn = Button(Round(Pal.BtnFace, Pal.Line, Pal.BtnDark), Round(Pal.BtnLight, Pal.Line, Pal.BtnDark), Round(Pal.BtnPress, Pal.Line));
            bubbleBtn = Button(Round(Pal.Bubble, Pal.BubbleDark, Pal.BubbleDark), Round(Pal.Lightest, Pal.BubbleDark, Pal.BubbleDark), Round(Pal.BubbleDark, Pal.Line), dot);
            tabOn = Button(Round(Pal.TitleA, Pal.Line), Round(Pal.TitleA, Pal.Line), Round(Pal.TitleA, Pal.Line));
            tabOff = Button(Round(Pal.WinFace, Pal.Line), Round(Pal.BtnLight, Pal.Line), Round(Pal.BtnPress, Pal.Line));

            // SNS · 메신저
            GUIStyle Circle(GUIStyle x) { x.border = new RectOffset(9, 9, 9, 9); return x; }
            nameStyle = Text(dot, 15); nameStyle.wordWrap = false;
            avatar = Circle(Boxed(Round(Pal.Lightest, Pal.Line, null, 8), 0)); avatar.font = dot; avatar.fontSize = 15; avatar.alignment = TextAnchor.MiddleCenter; avatar.wordWrap = false; avatar.clipping = TextClipping.Clip;
            ring = Circle(Boxed(Round(Pal.Hot, Pal.Hot, null, 8), 3));
            unreadDot = Circle(Boxed(Round(Pal.Hot, Pal.Hot, null, 8), 0));
            chatThem = Circle(Boxed(Round(Pal.Lightest, Pal.Gray, null, 8), 10)); chatThem.fontSize = 17;
            chatMe = Circle(Boxed(Round(Pal.TitleA, Pal.TitleA, null, 8), 10)); chatMe.font = dot; chatMe.fontSize = 20; chatMe.wordWrap = false;
            photo = Boxed(Round(Pal.Bubble, Pal.BubbleDark)); photo.font = dot; photo.alignment = TextAnchor.MiddleCenter;
            inputBar = Circle(Boxed(Round(Pal.Lightest, Pal.Line, null, 8), 4));
            pill = Circle(Button(Round(Pal.TitleA, Pal.Line, Pal.BtnDark, 8), Round(Pal.BtnLight, Pal.Line, Pal.BtnDark, 8), Round(Pal.BtnPress, Pal.Line, null, 8), dot));
            flat = Button(Tex(Pal.WinFace), Tex(Pal.BtnLight), Tex(Pal.BtnPress), dot); flat.border = new RectOffset(0, 0, 0, 0);
            divider = new GUIStyle { fixedHeight = 1, stretchWidth = true, margin = new RectOffset(0, 0, 6, 6) }; divider.normal.background = Tex(Pal.Line);

            foreach (var e in PartOrder)
            {
                var col = E[e].Color;
                var chip = Boxed(Round(col, Pal.Line), 3); chip.font = dot; chip.wordWrap = false;
                chips[e] = chip;
                partBtn[e] = Button(Round(Pal.Lightest, col), Round(Pal.WinFace, col), Round(col, Pal.Line), dot);
                partSel[e] = Button(Round(col, Pal.Line), Round(col, Pal.Line), Round(col, Pal.Line), dot);
            }
        }
    }
}
