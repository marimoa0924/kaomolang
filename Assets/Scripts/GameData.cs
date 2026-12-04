// 카오라인 데이터 (스펙 v6). Unity에 의존하지 않는 순수 C#. 수치는 모두 가안, Balance에서 조정한다.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Kaomoji
{
    public enum Emo { Joy, Sad, Anger, Surprise, Shy, Neutral }
    public enum Result { Perfect, Success, Creepy, Near, Wrong } // 앞일수록 좋다. Near: 같은 기분 묶음의 아쉬운 오답
    public enum Ending { None, Found, Collapse, Conquer, Absorb, Forgotten }
    public enum Slot { Morning, Afternoon, Night, Sleep }        // Sleep: 밤 행동을 마치고 그림일기를 고르는 중
    public enum Memory { DmWin, DmFail, ReplyGood, ReplyBad, Post }

    // 시스템 스위치와 처음 열리는 날 (Unlocks.csv). 열리기 전엔 UI도 숨는다
    public enum Feature { Upload, HomeFreq, Words, FastCool, Holdouts, Irony, Misuse, Typing, OverheatUpload, Contagion }

    public static class Balance
    {
        public const int Days = 15, FollowerGoal = 12000, PostsPerSlot = 3;
        public static int Act(int day) => day <= 5 ? 1 : day <= 10 ? 2 : 3;
        public const float UneasyFrom = 0.5f;
        // 해독 과열: 1~2일 탐색만 해도 2일차 밤 70을 처음 넘는다 (5×9+5 −12 → +5+15+5+15)
        public const float HeatAct = 5, HeatActSkilled = 4, HeatSleep = -12, NoiseFrom = 70;
        public const int NoiseGap = 3;
        public const float HomeFreq = -25, FastCool = -45, CoolGrowth = 5, FastCoolSus = 10;
        public const int FastCoolWindow = 3;
        public const float ShutSus = 30, ShutHeat = -50, HeatMaxAfterShut = 120;
        public const float HoldoutSus = 18, TrackerWrongSus = 15, TrackerPerfectSus = -10, SusDecay = 2;
        public const int UploadBase = 50, DecorBonus = 400, ConquerSusMax = 70, AbsorbPerfect = 20;
        public const double OverheatJackpot = 0.5; // [가안] 과열 업로드: 이 확률로 팔로워 ×2, 아니면 의심 +10
        public const float OverheatSus = 10;
        public static readonly int[] AffNeed = { 1, 2, 3 }; // DM 호감 0→1, 1→2, 2→3에 필요한 성공 수
        public const int GrowHeat = 3, GrowLetters = 6, GrowCool = 9, GrowNear = 12;

        // (팔로워, 의심도)
        public static (int f, float s) Reply(Result r) => r switch
        {
            Result.Perfect => (300, 0), Result.Success => (180, 0), Result.Creepy => (400, 10), Result.Near => (-40, 0), _ => (-120, 10),
        };
        public static (int f, float s) Upload(Result r) => r switch
        {
            Result.Perfect => (200, 0), Result.Success => (120, 0), Result.Creepy => (250, 10), Result.Near => (-20, 0), _ => (-60, 5),
        };
    }

    public class EmoInfo
    {
        public string Name, EyeL, EyeR, Mouth, Color, Shape; // Shape: 연한 색끼리 구분되게 색과 함께 붙는 모양
        public EmoInfo(string n, string l, string r, string m, string c, string shape) { Name = n; EyeL = l; EyeR = r; Mouth = m; Color = c; Shape = shape; }
    }

    // 정답 하나: 순수 감정(눈=입) 또는 시너지(눈≠입인데 말이 되는 조합)
    public class Answer
    {
        public Emo Eye, Mouth; public string Name;
        public Answer(Emo eye, Emo mouth, string name) { Eye = eye; Mouth = mouth; Name = name; }
    }

    public class Decor
    {
        public string Name, L, R;
        public Decor(string name, string l, string r) { Name = name; L = l; R = r; }
    }

    public class Post
    {
        public string Id, Author, Plain, Text, Clue; // Plain: 실제 문장. Text: 이모지를 섞은 글. Clue: 사진 장면
        public Answer[] Answers;
        public bool WantsCreepy, Holdout, Literal; // Holdout: 끝까지 글자를 쓰는 정상인. Literal: 틀리면 오역 후속 글
        public string Misuse;                      // 오역 후속 글이 엉뚱하게 쓰는 내 얼굴
        public Post Bad;                           // 단골이 지난 답장에 서운하면 대신 오는 글
        public bool Mention => Author != null || Misuse != null;
        public Post Clone() => (Post)MemberwiseClone();
    }

    // 소재 카드: 맞힌 글의 감정과 사진 장면 (트렌드 캐치)
    public class Card
    {
        public Emo Mood; public string Scene;
        public Card(Emo mood, string scene) { Mood = mood; Scene = scene; }
    }

    public class DmMsg
    {
        public Emo Mood; public string Text; public int Strength; // Strength: 입력 중 표시 길이 (감정 세기)
        public DmMsg(Emo mood, int strength, string text) { Mood = mood; Strength = strength; Text = text; }
    }

    public class Person
    {
        public string Id, Name, Icon, Special; public int Day; public bool Kaomoji, Foreign; // Kaomoji: 글 대신 카오모지만, Foreign: 번역기 말투라 글자가 많이 보인다
        public DmMsg[] Msgs; public Decor[] Gifts; public string Outburst; // 외계어 폭주 다음 날 반응
    }

    public class Word
    {
        public string Text, Glyph, Pic; // Glyph: 뜻 없는 고정 기호 묶음. Pic: 사전에서 고르는 그림 카드
        public Word(string text, string glyph, string pic) { Text = text; Glyph = glyph; Pic = pic; }
    }

    public readonly struct Unlock
    {
        public readonly int Day; public readonly bool On;
        public Unlock(int day, bool on) { Day = day; On = on; }
    }

    public static class GameData
    {
        // 기본은 v6 학습 지도. 게임은 Unlocks.csv로 덮어쓴다
        public static Dictionary<Feature, Unlock> UnlockTable = new()
        {
            [Feature.Upload] = new(2, true), [Feature.OverheatUpload] = new(2, true), [Feature.HomeFreq] = new(3, true),
            [Feature.Words] = new(6, true), [Feature.Irony] = new(6, true), [Feature.FastCool] = new(8, true), [Feature.Holdouts] = new(9, true),
            [Feature.Misuse] = new(1, true), [Feature.Typing] = new(1, true), [Feature.Contagion] = new(1, true),
        };

        // CSV: 시스템,열리는 날,켜짐(1/0). #으로 시작하는 줄과 모르는 이름은 건너뛴다
        public static Dictionary<Feature, Unlock> ParseUnlocks(string csv)
        {
            var table = new Dictionary<Feature, Unlock>(UnlockTable);
            foreach (var raw in csv.Split('\n'))
            {
                var f = raw.Trim().Split(',');
                if (f[0].StartsWith("#") || f.Length < 3 || !Enum.TryParse(f[0].Trim(), out Feature key) || !int.TryParse(f[1].Trim(), out var day)) continue;
                table[key] = new Unlock(day, f[2].Trim() == "1");
            }
            return table;
        }

        public static readonly Dictionary<Feature, (string name, string what)> FeatureInfo = new()
        {
            [Feature.Upload] = ("업로드", "맞힌 글이 소재 카드가 되고, 카드로 내 글을 올린다"),
            [Feature.OverheatUpload] = ("과열 업로드", "과열 70 이상에서 올리면 외계어가 섞인다. 대박 아니면 의심"),
            [Feature.HomeFreq] = ("고향 주파수", "행동 하나를 써서 과열 −25"),
            [Feature.Words] = ("단어 해독", "기호 묶음에 그림을 짝짓고, 셋씩 확인해 확정한다"),
            [Feature.Irony] = ("반어 이모지", "2막: 가라앉은 글에 웃는 이모지"),
            [Feature.FastCool] = ("급성 냉각", "행동 없이 과열 −45. 오늘 기억 하나가 지워진다"),
            [Feature.Holdouts] = ("정상인", "정복 50%부터 글자를 쓰는 사람. 답하면 의심 +18"),
            [Feature.Misuse] = ("오역 후속 글", "틀린 답장을 팬이 엉뚱하게 쓴 글이 다음 시간대에 온다"),
            [Feature.Typing] = ("입력 중 표시", "…가 길수록 감정이 세다"),
            [Feature.Contagion] = ("전염", "정복 진행도에 따라 피드가 카오모지로 바뀐다"),
        };

        public static readonly Emo[] Feelings = { Emo.Joy, Emo.Sad, Emo.Anger, Emo.Surprise, Emo.Shy };
        public static readonly Emo[] PartOrder = { Emo.Neutral, Emo.Joy, Emo.Shy, Emo.Sad, Emo.Anger, Emo.Surprise };
        public static readonly Emo[] MouthOrder = { Emo.Joy, Emo.Shy, Emo.Sad, Emo.Anger, Emo.Surprise }; // 처음 다섯 DM에서 얻는 순서

        // 주인공은 감정을 몸의 감각으로 부른다
        public static readonly Dictionary<Emo, EmoInfo> E = new()
        {
            [Emo.Joy] = new("반짝", "^", "^", "▽", "#FFA9DE", "★"),
            [Emo.Shy] = new("간질", ">", "<", "ω", "#CCB8F7", "♥"),
            [Emo.Sad] = new("축축", "T", "T", "﹏", "#BAE2FC", "▼"),
            [Emo.Anger] = new("따끔", "`", "´", "益", "#F29CFF", "◆"),
            [Emo.Surprise] = new("쿨", "ﾟ", "ﾟ", "Д", "#B6FBFF", "!"),
            [Emo.Neutral] = new("민짜", "・", "・", "_", "#D6DAE5", "-"),
        };

        public static string Face(Emo eye, Emo mouth, Decor d = null) => $"{d?.L}({E[eye].EyeL}{E[mouth].Mouth}{E[eye].EyeR}){d?.R}";
        public static string ResultName(Result r) => r switch { Result.Perfect => "완벽", Result.Success => "성공", Result.Creepy => "섬뜩", Result.Near => "아쉬움", _ => "오답" };
        public static Answer Pure(Emo e) => new(e, e, E[e].Name);
        public static int MoodOf(Emo e) => e switch { Emo.Joy or Emo.Shy => 0, Emo.Sad or Emo.Anger => 1, _ => 2 }; // 들뜸 / 가라앉음 / 멍함

        public static readonly Answer[] Synergies =
        {
            new(Emo.Sad, Emo.Joy, "괜찮은 척"), new(Emo.Joy, Emo.Anger, "질투"), new(Emo.Shy, Emo.Surprise, "두근"),
            new(Emo.Anger, Emo.Shy, "삐짐"), new(Emo.Surprise, Emo.Joy, "집착"),
        };
        public static Answer Syn(string name) => Synergies.First(s => s.Name == name);
        public static Answer SynergyOf(Emo eye, Emo mouth) => Synergies.FirstOrDefault(s => s.Eye == eye && s.Mouth == mouth);

        public static readonly Decor Paw = new("고양이 수염", "=", "="), Tear = new("눈물방울", "。゜", "゜。"), Hooray = new("만세", "ヽ", "ノ"),
            Heart = new("하트", "♥", "♥"), Star = new("별똥별", "☆彡", ""), Sparkle = new("반짝이", "✧", "✧");

        // ---------- 팬 글 ----------

        public const string Starlover = "별빛러버", Gloomcat = "우울한고양이", Doubter = "의심하는자";

        // 닉네임도 깨진 글자와 이모지로 보인다. 단골은 늘 같은 모양이라 알아볼 수는 있다
        public static string Handle(Post p) => p.Author switch
        {
            Starlover => "▒빛■버 ★", Gloomcat => "■울■■양■ =ｪ=", Doubter => "■심■■■ ?",
            _ => "■▒■ " + "♣♠§∞‡"[p.Id.Sum(c => c) % 5],
        };

        public static readonly Dictionary<Emo, string[]> Emojis = new()
        {
            [Emo.Joy] = new[] { "✨", "😆", "🎉" }, [Emo.Sad] = new[] { "😭", "💧", "😢" }, [Emo.Anger] = new[] { "💢", "😡", "🔥" },
            [Emo.Surprise] = new[] { "😱", "❗", "😳" }, [Emo.Shy] = new[] { "🥺", "💕", "☺" }, [Emo.Neutral] = new[] { "😐" },
        };
        static readonly (string re, string emoji)[] Interjections = { ("ㅋ+", "😂"), ("ㅎ+", "☺"), ("[ㅠㅜ]+", "😭"), ("헉", "😱"), ("엉엉", "😭"), ("흑흑", "😢"), ("히히", "☺") };

        // 실제 문장 → 팬 글: 감탄사를 이모지로, 정답 감정 이모지를 가운데와 끝에 하나씩. 한글은 화면에서 가린다
        public static string Emojify(string plain, IEnumerable<Answer> answers, int seed, bool ironic = false)
        {
            foreach (var (re, emoji) in Interjections) plain = System.Text.RegularExpressions.Regex.Replace(plain, re, emoji);
            var emos = answers.SelectMany(a => new[] { a.Eye, a.Mouth }).Distinct().ToList();
            string Pick(int k) { var e = emos[k % emos.Count]; return ironic && MoodOf(e) == 1 ? "😂" : Emojis[e][(seed + k) % Emojis[e].Length]; }
            var words = plain.Split(' ').ToList();
            words.Insert(Math.Max(1, words.Count / 2), Pick(0));
            words.Add(Pick(1));
            return string.Join(" ", words);
        }

        static Post P(string author, string clue, string plain, params Answer[] ans) => new() { Author = author, Clue = clue, Plain = plain, Answers = ans };
        static Post Creepy(Post p) { p.WantsCreepy = true; return p; }
        static Post Or(Post p, Post bad) { p.Bad = bad; return p; }

        // 단골 셋의 이어지는 이야기: 그날 아침 피드에 온다. 1일차는 튜토리얼용 고정 글 셋
        public static readonly Post[][] Story =
        {
            new[] { P(Starlover, "케이크", "오늘 생일이라 케이크 먹었어!!", Pure(Emo.Joy)), P(Gloomcat, "비 오는 창문", "비가 와서 하루 종일 우울해...", Pure(Emo.Sad)),
                    P(null, "꼬리 흔드는 강아지", "우리 강아지가 꼬리를 흔들어 줬어", Pure(Emo.Joy)) },
            new[] { P(Doubter, "밤 11시 50분 시계", "너 왜 매일 같은 시간에만 올려?", Pure(Emo.Anger)) },
            new[] { Or(P(Gloomcat, "따뜻한 코코아", "코코아 마시니까 조금 괜찮아졌어", Syn("괜찮은 척"), Pure(Emo.Sad)), P(Gloomcat, "텅 빈 의자", "아무도 내 얘기 안 들어줘", Pure(Emo.Sad))) },
            new[] { P(Starlover, "네 사진만 모은 폴더", "네 사진 벌써 백 장 모았어?!", Pure(Emo.Surprise), Pure(Emo.Joy)) },
            new[] { P(Doubter, "확대한 네 눈", "확대해 보니까 눈이 이상한데?", Pure(Emo.Surprise), Pure(Emo.Anger)) },
            new[] { Or(P(Gloomcat, "다시 켠 화분 조명", "화분에 다시 불 켜 봤어", Pure(Emo.Joy), Syn("괜찮은 척")), P(Gloomcat, "시든 꽃", "꽃이 다 시들었어", Pure(Emo.Sad))) },
            new[] { Creepy(P(Starlover, "네 사진으로 도배된 방", "방을 네 사진으로 다 채웠어!!!", Syn("집착"))) },
            new[] { Or(P(Doubter, "정전된 거리", "정전된 날에도 글이 올라왔잖아?", Pure(Emo.Surprise)), P(Doubter, "신고 화면", "신고할 거야. 넌 사람이 아니야!!", Pure(Emo.Anger))) },
            new[] { Or(P(Gloomcat, "무릎 위 고양이", "고양이가 무릎에 올라왔어..", Pure(Emo.Shy), Pure(Emo.Joy)), P(Gloomcat, "이삿짐 상자", "이사 가기 싫어", Pure(Emo.Sad))) },
            new[] { Creepy(P(Starlover, "네 얼굴을 오린 가면", "네 얼굴 가면 만들었어 보여줄까", Syn("집착"))) },
            new[] { Or(P(Doubter, "하늘의 이상한 빛", "하늘에 이상한 빛이 떴어?!", Pure(Emo.Surprise)), P(Doubter, "박제한 캡처", "다 박제해 뒀어. 끝이야!!!", Pure(Emo.Anger))) },
            new[] { Or(P(Gloomcat, "동네 공원 벤치", "오늘 처음으로 밖에 나가 봤어 생각보다 괜찮아", Pure(Emo.Joy), Syn("괜찮은 척")), P(Gloomcat, "닫힌 커튼", "이제 아무것도 안 할래…", Pure(Emo.Sad))) },
            new[] { P(Starlover, "1년 전 첫 댓글 캡처", "처음 팔로우한 날 기억해? 그때 첫 댓글 아직 캡처해 뒀어..!", Pure(Emo.Shy), Syn("두근")) },
            new[] { Or(P(Doubter, "관찰 기록 메모장", "내가 틀렸을지도 몰라. 그래도 계속 지켜볼 거야", Syn("삐짐"), Pure(Emo.Anger)), P(Doubter, "박제한 캡처", "네 정체 다 알아냈어. 곧 터뜨린다!!!", Pure(Emo.Anger))) },
            new Post[0],
        };

        // 오역 후속 글: 틀린 답장의 얼굴을 팬이 엉뚱한 상황에 쓴다
        public static Post MisuseFollowup(Post original, string face, int n)
        {
            var plain = $"{original.Clue} 사진에 네 얼굴 붙였어! 이거 맞지?";
            return new Post
            {
                Id = $"m{n}", Author = original.Author, Plain = plain, Clue = $"{original.Clue}에 붙은 {face}",
                Text = face + " " + Emojify(plain, original.Answers, n), Answers = original.Answers, Misuse = face,
            };
        }

        // 한 줄: 정답|실제 문장|사진 장면|반응|(색 단서, 안 씀)|L(오역 표시)
        // 정답 코드: J반짝 S축축 A따끔 U쿨 H간질, 시너지 T괜찮은척 G질투 D두근 P삐짐 O집착(섬뜩 환영). 정답 둘은 J+U
        const string PoolTable = @"
J|오늘 시험 끝났다 자유다!!|[사진] 찢어진 문제지|[시각] 오후 2시|F
J|첫 월급 받아서 엄마 선물 샀어|[사진] 꽃다발과 봉투|[반응] 박수×12|F
J|드디어 고양이 입양했어!!|[사진] 박스 속 아기 고양이|[반응] 하트×40|F
J|오늘 날씨 미쳤다 하늘 봐|[사진] 새파란 하늘|[시각] 오전 11시|P
J|떡볶이 무한리필 성공|[사진] 산더미 떡볶이|[반응] 웃음×9|F
J|버스 딱 맞춰 탔다 오늘 운 좋아|[사진] 버스 손잡이|[시각] 오전 8시|P
J|친구가 깜짝 생일파티 해 줬어|[사진] 고깔모자|[반응] 케이크×21|F
J|복권 오천 원 당첨ㅋㅋ|[사진] 긁은 복권|[반응] 웃음×15|P
J|헬스 백일 달성!!|[사진] 운동화|[반응] 박수×30|F
J|드라마 마지막 화 해피엔딩이야|[사진] 엔딩 크레딧|[시각] 밤 11시|P
J|첫눈 온다 첫눈!!|[사진] 하얀 창밖|[반응] 눈사람×50|F
J|강아지랑 바다 왔어|[사진] 모래사장 발자국|[반응] 하트×18|F
J|라면 물 딱 맞췄다|[사진] 완벽한 라면|[반응] 박수×4|F
J|오늘 처음으로 자전거 탔어!|[사진] 보조 바퀴 뗀 자전거|[반응] 박수×16|F
J|퇴근이다 퇴근!!|[사진] 사무실 불 끄는 손|[시각] 오후 6시|F
J|월급날이다 치킨 시킨다|[사진] 치킨 상자|[반응] 침×22|F
J|화분에 꽃이 처음 폈어|[사진] 작은 꽃봉오리|[반응] 축하×7|P
J|오랜만에 푹 잤다 개운해|[사진] 햇살 든 이불|[시각] 오전 10시|P
S|오늘도 혼자 밥 먹었어|[사진] 편의점 도시락 하나|[시각] 밤 9시|F
S|키우던 햄스터가 떠났어|[사진] 빈 쳇바퀴|[반응] 눈물×33|F|L
S|면접 또 떨어졌다|[사진] 구겨진 정장|[시각] 오후 6시|F|L
S|이사 가는 친구 배웅했어|[사진] 떠나는 트럭|[반응] 눈물×8|P
S|비 오는데 우산 잃어버렸어|[사진] 젖은 신발|[시각] 밤 10시|F
S|할머니 집 팔렸대|[사진] 오래된 대문|[반응] 눈물×12|P|L
S|아무도 내 생일 몰랐어|[사진] 초 하나 꽂은 빵|[시각] 자정|F|L
S|좋아하던 가게가 문 닫았어|[사진] 임대 문의 종이|[반응] 슬픔×20|P|L
S|폰 사진이 다 날아갔어|[사진] 텅 빈 앨범|[시각] 새벽 2시|N
S|연락이 끊긴 친구 꿈을 꿨어|[사진] 흐릿한 단체 사진|[시각] 새벽 5시|P
S|키링 줄이 끊어졌어|[사진] 떨어진 키링|[반응] 토닥×3|P
S|휴가 끝났다 내일 출근|[사진] 캐리어|[시각] 일요일 밤|F
S|동생이 군대 갔어|[사진] 빈 방 침대|[반응] 토닥×15|F|L
S|오늘따라 집이 너무 조용해|[사진] 꺼진 TV|[시각] 밤 12시|P
A|택배 또 분실됐어!!|[사진] 빈 현관|[반응] 화남×14|F|L
A|층간소음 새벽 세 시에 실화냐|[사진] 천장|[시각] 새벽 3시|F
A|지하철에서 발 밟고 사과도 안 해|[사진] 밟힌 운동화|[반응] 빡침×22|F
A|조별과제 나만 했어!!|[사진] 혼자 쓴 보고서|[반응] 분노×40|F|L
A|배달 음식 반이 쏟아져서 왔어|[사진] 엎어진 짜장면|[반응] 화남×9|F
A|게임 마지막 판에 렉 걸림|[사진] 멈춘 화면|[시각] 새벽 1시|P
A|새치기하고 모른 척하더라|[사진] 긴 줄|[반응] 빡침×17|F
A|와이파이 비번 누가 바꿨어!!|[사진] 연결 안 됨|[반응] 화남×6|P
A|우산 빌려 갔는데 안 돌려줌|[사진] 빈 우산꽂이|[반응] 분노×11|P
A|알람 끄고 다시 잠들었다 망했어|[사진] 지각 문자|[시각] 오전 9시 40분|N
A|에어컨 고장 났는데 수리 일주일 뒤래|[사진] 땀범벅 선풍기|[반응] 분노×19|F
A|친구가 스포했어!!!|[사진] 영화 티켓|[반응] 분노×28|F|L
A|주차 자리에 누가 짐을 쌓아 놨어|[사진] 막힌 주차칸|[반응] 화남×10|F
A|회의가 또 연장됐어|[사진] 꽉 찬 일정표|[시각] 오후 8시|P
U|길에서 연예인 봤어!!|[사진] 흔들린 뒷모습|[반응] 헉×60|F
U|자고 일어났더니 눈이 1미터?!|[사진] 문을 막은 눈|[반응] 헉×35|F
U|냉장고에서 작년 케이크 나옴|[사진] 곰팡이 상자|[반응] 소름×19|P
U|우리 집 고양이가 문을 열었어?!|[사진] 열린 문|[반응] 헉×27|F
U|시험 범위가 바뀌었대?!|[사진] 공지 캡처|[시각] 시험 전날 밤|P
U|하늘에 무지개가 두 개야|[사진] 쌍무지개|[반응] 와×44|F
U|십 년 전 일기장을 찾았어|[사진] 낡은 공책|[반응] 헉×10|N
U|엘리베이터에 갇혔었어!!|[사진] 비상벨|[반응] 헉×23|F|L
U|산 지 하루 만에 할인함|[사진] 가격표 두 장|[반응] 헉×15|P
U|우리 동네에 외계인 목격담이?!|[사진] 흐린 빛 사진|[반응] 외계인×88|F
U|유리컵이 혼자 깨졌어?!|[사진] 깨진 컵|[반응] 소름×12|P
U|택배 상자에 다른 사람 물건이?!|[사진] 모르는 인형|[반응] 헉×9|P
U|지갑에서 오만 원이 나왔어?!|[사진] 접힌 지폐|[반응] 헉×14|F
U|옆집이 우리 고모였대|[사진] 현관문 두 개|[반응] 헉×31|P
H|짝사랑한테 인사받았어..|[사진] 떨리는 손|[반응] 두근×12|F
H|발표 때 목소리 떨렸어|[사진] 발표 자료|[반응] 토닥×6|P|L
H|칭찬받았는데 뭐라 할지 몰랐어|[사진] 칭찬 스티커|[반응] 미소×9|F
H|넘어졌는데 다들 봤어..|[사진] 무릎 밴드|[반응] 웃음×13|P|L
H|첫 영상 올렸어 봐 줘..|[사진] 업로드 화면|[반응] 응원×20|F
H|노래방에서 고음 삑사리 났어|[사진] 마이크|[반응] 웃음×31|P
H|잘못 보낸 문자 읽음 표시 떴다|[사진] 메신저 화면|[시각] 밤 12시|F
H|머리 잘랐는데 너무 짧아..|[사진] 모자 쓴 셀카|[반응] 귀여워×24|F
H|모르는 사람한테 손 흔들었어|[사진] 손 흔드는 그림|[반응] 웃음×18|P
H|사진 찍힐 때 눈 감았어|[사진] 눈 감은 단체 사진|[반응] 귀여워×7|N
H|선생님을 엄마라고 불렀어|[사진] 교실|[반응] 웃음×44|F
H|처음으로 춤 영상 찍어 봤어|[사진] 거울 앞|[반응] 귀여워×21|P
H|좋아요 백 개 넘었어 고마워..|[사진] 알림 숫자|[반응] 축하×19|F
H|길에서 내 노래 흥얼거리다 들켰어|[사진] 이어폰|[반응] 웃음×11|P
T|괜찮아 원래 혼자가 편해|[사진] 혼자 켠 케이크|[시각] 밤 11시|P
T|떨어졌지만 다음엔 붙겠지 뭐|[사진] 불합격 메일|[반응] 토닥×14|P
T|헤어졌는데 생각보다 괜찮아ㅎㅎ|[사진] 지운 커플 사진|[시각] 새벽 3시|N
T|웃으면서 출근했어 웃으면서|[사진] 월요일 아침 지하철|[시각] 오전 7시|P
T|오늘도 무사히 버텼다 하하|[사진] 퇴근길 노을|[시각] 오후 7시|P
T|아픈데 그래도 학교 왔어 히히|[사진] 마스크와 체온계|[반응] 토닥×9|N
G|친구가 나보다 먼저 합격했대 축하해|[사진] 합격 인증|[반응] 박수×25|N
G|동생이 새 폰 샀대 좋겠다~|[사진] 언박싱|[반응] 부러워×11|P
G|옆자리 사람만 칭찬받음 ㅎㅎ|[사진] 상장|[반응] 박수×5|N
G|전 애인이 결혼한대 축하해~|[사진] 청첩장|[시각] 밤 2시|N
G|룸메가 또 택배 받았다 좋겠다|[사진] 쌓인 상자|[반응] 부러워×8|N
G|단짝이 새 친구랑 여행 갔대 좋겠네|[사진] 바다 사진|[반응] 부러워×13|N
D|고백받았어!!! 어떡해|[사진] 쪽지|[반응] 두근×70|P
D|내일 첫 데이트야 잠이 안 와|[사진] 옷 고르는 침대|[시각] 새벽 1시|P
D|좋아하는 사람이 내 글에 좋아요 눌렀어|[사진] 알림 화면|[반응] 꺄×33|N
D|무대 올라가기 오 분 전|[사진] 무대 뒤|[반응] 응원×40|P
D|그 사람이랑 우산 같이 썼어|[사진] 우산 하나|[반응] 두근×26|P
D|오디션 결과 발표 일 분 전|[사진] 새로고침 버튼|[시각] 오후 5시 59분|N
P|또 나만 빼고 놀러 갔대 흥|[사진] 단체 사진|[반응] 흥×9|N
P|생일인데 문자 하나 없냐|[사진] 조용한 폰|[시각] 밤 10시|P
P|기다렸는데 답장 없어 흥|[사진] 읽음 표시|[반응] 흥×12|N
P|내 푸딩 누가 먹었어|[사진] 빈 푸딩 컵|[반응] 흥×20|P
P|나만 단톡방 초대 안 됐어|[사진] 단톡방 목록|[반응] 흥×7|N
P|약속 시간 한 시간 지났는데 연락 없음|[사진] 시계|[시각] 오후 3시|P
O|너 사진 전부 저장했어 전부|[사진] 폴더 수백 개|[반응] 소름×30|N
O|매일 네 글 기다려 매일매일|[사진] 새로고침 화면|[시각] 새벽 4시|N
O|네가 간 카페 나도 가 봤어|[사진] 같은 자리 같은 컵|[반응] 소름×21|N
J+U|깜짝 선물이 문 앞에 있어!!|[사진] 리본 상자|[반응] 헉×20|P
S+T|괜찮은데 왜 눈물이 나지|[사진] 젖은 베개|[시각] 새벽 4시|P
A+U|내 자전거가 사라졌어?!|[사진] 끊긴 자물쇠|[반응] 헉×17|P
H+D|그 사람이 내 이름을 불렀어|[사진] 떨리는 메모|[반응] 두근×22|P
S+A|또 약속 취소래 진짜…|[사진] 취소 문자|[시각] 오후 7시|N
J+H|칭찬 스티커 백 개 모았다!|[사진] 스티커 판|[반응] 박수×13|F
U+J|길고양이가 내 무릎에 올라왔어|[사진] 무릎 위 고양이|[반응] 귀여워×45|P
A+P|동생이 내 옷 몰래 입고 나감|[사진] 텅 빈 옷장|[반응] 흥×15|P
S+H|발표 망쳐서 숨고 싶어|[사진] 이불 속|[시각] 밤 11시|P
G+J|친구 결혼식 다녀왔어 행복해 보이더라|[사진] 부케|[반응] 축하×30|N
J+T|이사 끝! 허리는 나갔지만 좋아|[사진] 쌓인 상자|[반응] 토닥×10|P
U+A|월세가 또 오른대?!|[사진] 고지서|[반응] 헉×24|P
";

        // 정복 50%부터: 다들 카오모지로만 말하는 걸 이상하게 여기는 사람들
        const string UneasyTable = @"
U|요즘 다들 왜 말 대신 얼굴만 보내?|[사진] 카오모지로 가득한 단톡방|[반응] 헉×13|P
S|친구가 더 이상 글자로 대답을 안 해|[사진] 얼굴만 쌓인 메신저|[시각] 새벽 2시|P
A|회사 공지까지 카오모지로 왔어 이게 맞아?|[사진] 얼굴 한 줄짜리 공지|[반응] 화남×20|F
U+S|엄마가 내 이름 대신 얼굴만 보내|[사진] 엄마의 메시지|[시각] 밤 11시|N
S|나만 아직 글자를 쓰는 것 같아 무서워|[사진] 혼자 쓴 긴 글|[반응] 없음|N
A+U|이거 다 저 계정 때문 아니야?|[사진] 네 프로필 캡처|[반응] 의심×44|P
U|뉴스 앵커가 오늘 한마디도 안 했어|[사진] 웃기만 하는 앵커|[반응] 헉×50|P
S+T|괜찮아 나도 곧 따라 하게 되겠지|[사진] 얼굴로 가득한 연습장|[시각] 새벽 4시|N
A|글자를 쓰면 다들 이상하게 쳐다봐|[사진] 지하철 사람들의 같은 표정|[반응] 화남×9|P
U|길거리 간판이 전부 얼굴로 바뀌었어|[사진] 얼굴 간판|[반응] 헉×70|P
";

        static readonly Dictionary<char, Answer> Codes = new()
        {
            ['J'] = Pure(Emo.Joy), ['S'] = Pure(Emo.Sad), ['A'] = Pure(Emo.Anger), ['U'] = Pure(Emo.Surprise), ['H'] = Pure(Emo.Shy),
            ['T'] = Syn("괜찮은 척"), ['G'] = Syn("질투"), ['D'] = Syn("두근"), ['P'] = Syn("삐짐"), ['O'] = Syn("집착"),
        };

        static IEnumerable<Post> ParseTable(string table, string idPrefix)
        {
            int n = 0;
            foreach (var line in table.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
            {
                var f = line.Split('|');
                var ans = f[0].Split('+').Select(c => Codes[c[0]]).ToArray();
                yield return new Post
                {
                    Id = $"{idPrefix}{n++}", Plain = f[1], Clue = f[2].Replace("[사진] ", ""), Answers = ans,
                    Text = Emojify(f[1], ans, f[1].Sum(c => c)), WantsCreepy = f[0] == "O", Literal = f.Length > 5 && f[5] == "L",
                };
            }
        }

        public static readonly List<Post> Pool = ParseTable(PoolTable, "r").ToList();
        public static readonly List<Post> Uneasy = ParseTable(UneasyTable, "u").Select(p => { p.Holdout = true; return p; }).ToList();

        static GameData()
        {
            for (int d = 0; d < Story.Length; d++)
                for (int i = 0; i < Story[d].Length; i++)
                    foreach (var (p, id) in new[] { (Story[d][i], $"d{d + 1}p{i}"), (Story[d][i].Bad, $"d{d + 1}p{i}b") })
                        if (p != null) { p.Id = id; p.Text = Emojify(p.Plain, p.Answers, d * 7 + i); }
        }

        // ---------- DM 네 명 (날짜로 해금) ----------

        public static readonly Person[] People =
        {
            new() { Id = "otaku", Name = "카오모지 덕후", Icon = "(=^・^=)", Day = 1, Kaomoji = true, Special = "덕후가 직접 그린 카오모지 스티커를 보내 왔다. 하나 고르래.",
                Gifts = new[] { Paw, Sparkle }, Outburst = "(ﾟ∀ﾟ)!!! (ﾟ∀ﾟ)!!! 어젯밤 그 글자 뭐야 너무 좋아",
                Msgs = new[] { new DmMsg(Emo.Joy, 2, "(^▽^)/"), new DmMsg(Emo.Sad, 2, "(T﹏T)"), new DmMsg(Emo.Shy, 1, "(>ω<)"), new DmMsg(Emo.Surprise, 3, "(ﾟДﾟ)!!"), new DmMsg(Emo.Anger, 2, "(`益´)"), new DmMsg(Emo.Joy, 3, "＼(^▽^)／") } },
            new() { Id = "influ", Name = "은퇴한 인플루언서", Icon = "(￣ー￣)", Day = 4, Special = "옛 협찬품 상자를 열어 보여 준다. 하나 가져가래.",
                Gifts = new[] { Star, Heart }, Outburst = "어젯밤 그거 노린 거야? 조회수 미쳤더라",
                Msgs = new[] { new DmMsg(Emo.Joy, 2, "요즘 네 계정 잘 크더라 뿌듯해"), new DmMsg(Emo.Sad, 2, "옛날 내 사진 보다가 좀 울었어"), new DmMsg(Emo.Anger, 3, "내 옛날 글 도용한 계정 봤어 진짜 화나"),
                               new DmMsg(Emo.Surprise, 2, "알고리즘 또 바뀌었대 대박"), new DmMsg(Emo.Shy, 1, "사실 나 너 몰래 응원 중이야") } },
            new() { Id = "foreign", Name = "외국인 팬", Icon = "(・ω・)ノ", Day = 7, Foreign = true, Special = "고향 과자를 소포로 보냈다. 상자에 장식이 두 개.",
                Gifts = new[] { Hooray, Tear }, Outburst = "어제 당신 글 번역기 고장 났어요. 근데 이해했어요",
                Msgs = new[] { new DmMsg(Emo.Joy, 2, "당신 게시물 나를 행복하게 만든다 감사합니다"), new DmMsg(Emo.Sad, 2, "오늘 나는 집이 보고 싶습니다 비가 온다"),
                               new DmMsg(Emo.Surprise, 3, "한국 편의점 너무 놀라운 것입니다"), new DmMsg(Emo.Anger, 1, "버스가 나를 두고 갔다 화가 납니다"), new DmMsg(Emo.Shy, 2, "당신 나의 첫 한국 친구 입니까") } },
            new() { Id = "tracker", Name = "도시전설 추적자", Icon = "(◉_◉)", Day = 10, Special = "추적자가 모은 증거 사진을 같이 보자고 한다. 하나 골라 달래.",
                Gifts = new[] { Star, Tear }, Outburst = "어젯밤 그 글자… 너도 봤지? 그놈이 근처에 있어",
                Msgs = new[] { new DmMsg(Emo.Surprise, 3, "어젯밤 하늘에 또 빛이 떴어"), new DmMsg(Emo.Joy, 2, "너만은 내 말 믿어 줘서 좋아"), new DmMsg(Emo.Anger, 2, "다들 날 미친 사람 취급해"),
                               new DmMsg(Emo.Sad, 2, "증거가 또 지워졌어"), new DmMsg(Emo.Shy, 1, "너는 내가 아는 가장 인간다운 사람이야") } },
        };
        public const string Tracker = "tracker", Influencer = "influ";

        // ---------- 단어 해독 (6일차). 기호 묶음엔 뜻이 없다: 1:1 대응 해독이 아니다 ----------

        public static readonly Word[] Words =
        {
            new("나", "§¶", "☝"), new("너", "‡∞", "👉"), new("우리", "¤†", "👥"),
            new("엄마", "♣§", "👩"), new("친구", "∞¶", "🤝"), new("혼자", "†‡", "🚶"),
            new("오늘", "♠¤", "📅"), new("또", "¶♣", "🔁"), new("왜", "∞†", "❓"),
            new("좋아", "‡♠", "👍"), new("사랑", "¤∞", "💕"), new("귀여", "§♠", "🐱"),
        };
        public const int PageSize = 3;

        // 글 안 단어: 띄어쓰기 덩어리가 그 단어로 시작하면 (뒤의 조사는 깨진 글자로 남는다)
        public static IEnumerable<int> WordsIn(string plain) =>
            plain.Split(' ').SelectMany(tok => Enumerable.Range(0, Words.Length).Where(i => tok.StartsWith(Words[i].Text))).Distinct();

        // ---------- 성장 · 엔딩 · 연출 ----------

        public static readonly Dictionary<int, (string stamp, string what)> Growth = new()
        {
            [Balance.GrowHeat] = ("~↓", "답장 과열 −1"), [Balance.GrowLetters] = ("■→가", "보이는 글자 +1"),
            [Balance.GrowCool] = ("❄+", "모든 냉각 +5"), [Balance.GrowNear] = ("♥=", "아쉬운 오답에 팔로워가 줄지 않는다"),
        };

        public static readonly Dictionary<Ending, (string title, string text, string missed)> Endings = new()
        {
            [Ending.Found] = ("발각", "의태가 풀린 사진 한 장이 퍼졌다. 촉수가, 눈이 일곱 개가.", "의심도 100"),
            [Ending.Collapse] = ("붕괴", "태블릿에 에러 창만 끝없이 뜬다…", "셧다운 뒤 과열 120"),
            [Ending.Conquer] = ("정복", "어느 날부터 행성이 카오모지만으로 말하기 시작한다. (^▽^) (^▽^) (^▽^)", "팔로워 12,000 + 의심도 70 미만"),
            [Ending.Absorb] = ("물듦", "너는 행성의 글자로 긴 글을 쓴다…", "완벽 20번"),
            [Ending.Forgotten] = ("잊힘", "아무도 기억하지 않는 계정. 모행성에서 소환 메시지가 온다.", "그 외 전부"),
        };

        public static readonly string[] NoiseMessages =
        {
            "해독 회로가 과열되었습니다.", "인간 글자를 너무 많이 읽었습니다.", "머리에서 김이 납니다. (^▽T)",
            "촉수를 숨길 힘이 모자랍니다.", "ㅇ ㅏ ㄴ ㄴ ㅕ ㅇ 하 세 요", "번역 모듈 온도 위험.",
        };
    }
}
