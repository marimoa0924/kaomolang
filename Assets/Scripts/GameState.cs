// 게임 규칙 (스펙 v6). Unity에 의존하지 않아 EditMode 테스트로 검증한다.
using System;
using System.Collections.Generic;
using System.Linq;
using static Kaomoji.GameData;

namespace Kaomoji
{
    public readonly struct Delta
    {
        public readonly int F; public readonly float S, H; // 팔로워, 의심도, 해독 과열
        public Delta(int f, float s, float h) { F = f; S = s; H = h; }
    }

    public class DmLog { public Person Who; public DmMsg Msg; public string Reply; public Result? R; }

    public class GameState
    {
        public int Day = 1, Followers, Perfects;
        public float Sus, Heat, HeatMax = 100;
        public Slot Slot;
        public Ending Ending;
        public bool BrokeDown, JustShutDown, OutburstNews; // JustShutDown: 화면이 연출을 시작하면 끈다. OutburstNews: 셧다운 다음 날 아침 반응
        public string NoiseMsg;                             // 과열 70을 넘은 순간의 메시지. 화면이 보여 주고 비운다
        public bool Busy;                                   // 행동을 했고 결과창을 닫기 전. 닫아야(EndAction) 시간이 흐른다
        public string LastFace;

        public List<Emo> Mouths = new() { Emo.Neutral }; // 눈은 여섯 개 모두 처음부터
        public List<Decor> Decors = new();
        public List<Card> Cards = new();
        public HashSet<string> FoundSynergies = new();

        public List<Post> Feed = new();
        public Result?[] Replies = Array.Empty<Result?>();

        public DmLog Dm;                       // 오늘 아침 DM. R이 null이면 아직 답하지 않음
        public List<DmLog> DmHistory = new();
        public (Person who, int lv)? Special;  // 호감 레벨업 특수 이벤트: 장식 둘 중 하나
        public Dictionary<string, int> Hearts = new(), Level = new();
        int dmCount;

        public List<Memory> Scenes = new();    // 오늘 그림일기 후보
        public int Erased;                     // 급성 냉각으로 지워진 장면 수
        int lastFastCool = -99, reliefDay, boostDay, lastNoiseDay = -99, noiseNext, holdoutNext, misuseN;
        bool susRose;
        Person lastDmWho;

        public HashSet<int> SeenWords = new(), KnownWords = new();
        public Dictionary<int, int> Guess = new(); // 단어 → 고른 그림(연필)

        public HashSet<Feature> Off = new();
        public Dictionary<Feature, Unlock> Unlocks = new(UnlockTable);
        public bool On(Feature f) => !Off.Contains(f) && Unlocks.TryGetValue(f, out var u) && u.On && Day >= u.Day;

        readonly Random rng;
        readonly List<Post> pool;
        readonly List<(Post post, string face)> misusePending = new();
        public Dictionary<string, bool> RegularHappy = new();

        public GameState(int? seed = null)
        {
            rng = seed.HasValue ? new Random(seed.Value) : new Random();
            // 1일차는 튜토리얼용 고정 글(반짝·축축·따끔 쉬운 글), 그다음부터 판마다 섞인 글 (다회차)
            var day1 = new[] { 0, 18, 32, 1, 19, 33 }.Select(i => Pool[i]).ToList();
            pool = day1.Concat(Pool.Except(day1).OrderBy(_ => rng.Next())).ToList();
            StartDay();
        }

        public int Act => Balance.Act(Day);
        public float Conquest => Math.Min(1, (float)Followers / Balance.FollowerGoal);
        public float HeatPerAct => Day >= Balance.GrowHeat ? Balance.HeatActSkilled : Balance.HeatAct;
        public float CoolBonus => Day >= Balance.GrowCool ? Balance.CoolGrowth : 0;
        public bool Tutorial;                  // 튜토리얼 동안 특수 이벤트는 미룬다 (끝나면 뜬다)
        public bool SpecialNow => Special != null && !Tutorial;
        public bool CanAct => Slot != Slot.Sleep && !Busy && Dm?.R != null && !SpecialNow && Ending == Ending.None;
        public bool FastCoolUsed => lastFastCool == Day;
        public bool FastCoolRisky => Day - lastFastCool <= Balance.FastCoolWindow;

        // 팬 글에서 읽히는 한글 수: 한두 글자로 시작해 팔로워와 6일차 성장으로 는다
        public int Letters(int hangul) =>
            Math.Min(hangul, 1 + (Day >= Balance.GrowLetters ? 1 : 0) + (int)(hangul * Conquest));

        // ---------- 판정 ----------

        // 정답마다 판정해 가장 좋은 것. 눈이 틀려도 같은 기분 묶음이면 아쉬운 오답. 섬뜩을 원하는 글엔 섬뜩도 완벽
        public static Result Judge(Emo eye, Emo mouth, IEnumerable<Answer> answers, bool wantsCreepy = false)
        {
            var best = Result.Wrong;
            foreach (var a in answers)
            {
                var r = eye != a.Eye ? (MoodOf(eye) == MoodOf(a.Eye) ? Result.Near : Result.Wrong)
                    : mouth == a.Mouth ? Result.Perfect : mouth == Emo.Neutral ? Result.Success : Result.Creepy;
                if (r == Result.Creepy && wantsCreepy) r = Result.Perfect;
                if (r < best) best = r;
            }
            return best;
        }
        public static Result Judge(Emo eye, Emo mouth, Emo ans) => Judge(eye, mouth, new[] { Pure(ans) });

        // ---------- 수치 ----------

        void AddSus(float n)
        {
            if (n > 0) susRose = true;
            Sus = Math.Clamp(Sus + n, 0, 100);
            if (Sus >= 100 && Ending == Ending.None) Ending = Ending.Found;
        }

        void AddHeat(float n)
        {
            float before = Heat;
            Heat = Math.Clamp(Heat + n, 0, HeatMax);
            // 70을 넘는 순간 노이즈와 메시지. 매번이면 짜증 나니까 사흘에 한 번
            if (before < Balance.NoiseFrom && Heat >= Balance.NoiseFrom && Day - lastNoiseDay >= Balance.NoiseGap)
            {
                NoiseMsg = NoiseMessages[noiseNext++ % NoiseMessages.Length];
                lastNoiseDay = Day;
            }
            if (Heat < HeatMax || Ending != Ending.None) return;
            if (BrokeDown) { Ending = Ending.Collapse; return; }
            // 셧다운: 플레이어에겐 꺼진 화면. 실은 그 사이 DM·SNS에 외계어를 터뜨렸다 (다음 날 아침에 안다)
            BrokeDown = JustShutDown = OutburstNews = true;
            HeatMax = Balance.HeatMaxAfterShut;
            Heat += Balance.ShutHeat;
            AddSus(Balance.ShutSus);
        }

        Delta Apply(float f, float s, float h)
        {
            float sus0 = Sus, heat0 = Heat;
            int f0 = Followers;
            Followers = Math.Max(0, Followers + (int)f);
            AddSus(s);
            AddHeat(h);
            return new Delta(Followers - f0, Sus - sus0, Heat - heat0);
        }

        // ---------- 하루 ----------

        void StartDay()
        {
            susRose = false;
            Scenes.Clear(); Erased = 0;
            if (Day == reliefDay) AddHeat(-5); // 어제 일기: DM 실패에서 배운다
            var open = People.Where(p => Day >= p.Day).ToList();
            var who = open.FirstOrDefault(p => p.Day == Day) ?? open[(Day - 1) % open.Count]; // 해금된 날엔 새 사람이 먼저
            int sent = DmHistory.Count(d => d.Who == who);
            Dm = new DmLog { Who = who, Msg = who.Msgs[sent % who.Msgs.Length] };
            BuildFeed();
        }

        // 시간대마다 피드 3개. 아침엔 단골 이야기, 오역 후속 글은 바로 다음 시간대
        void BuildFeed()
        {
            Feed = new List<Post>();
            if (Slot == Slot.Morning && Day <= Story.Length)
                Feed.AddRange(Story[Day - 1].Select(p => p.Bad != null && RegularHappy.TryGetValue(p.Author, out var ok) && !ok ? p.Bad : p));
            foreach (var (post, face) in misusePending) Feed.Add(MisuseFollowup(post, face, misuseN++));
            misusePending.Clear();
            if (Slot == Slot.Morning && On(Feature.Holdouts) && Conquest >= Balance.UneasyFrom && holdoutNext < Uneasy.Count) Feed.Add(Uneasy[holdoutNext++]);
            while (Feed.Count < Balance.PostsPerSlot && NextPool() is { } p) Feed.Add(p);
            for (int k = 0; k < Feed.Count; k++)
            {
                var p = Feed[k];
                // 2막의 반어: 가라앉은 글에 웃는 이모지
                if (Act == 2 && On(Feature.Irony) && !p.Mention && !p.Holdout && p.Id.Sum(c => c) % 2 == 0 && p.Answers.All(a => MoodOf(a.Eye) == 1))
                {
                    p = p.Clone();
                    p.Text = Emojify(p.Plain, p.Answers, p.Id.Sum(c => c), ironic: true);
                    Feed[k] = p;
                }
                if (On(Feature.Words)) SeenWords.UnionWith(WordsIn(p.Plain));
            }
            Feed = Feed.OrderByDescending(p => p.Mention).ToList(); // 멘션이 맨 위
            Replies = new Result?[Feed.Count];
        }

        // 막마다 난이도: 1막은 감정 하나뿐인 쉬운 글, 3막은 정답 둘·섬뜩을 반기는 글 먼저
        bool FitsAct(Post p) => Act == 1 ? p.Answers.Length == 1 && p.Answers[0].Eye == p.Answers[0].Mouth && !p.WantsCreepy
            : Act == 3 ? p.Answers.Length > 1 || p.WantsCreepy : true;

        Post NextPool()
        {
            if (pool.Count == 0) pool.AddRange(Pool.OrderBy(_ => rng.Next())); // shortcut: 풀을 다 쓰면 다시 섞어 반복. 30일판에선 글을 늘린다
            var p = pool.FirstOrDefault(FitsAct) ?? pool.FirstOrDefault();
            if (p != null) pool.Remove(p);
            return p;
        }

        public void EndAction()
        {
            if (!Busy) return;
            Busy = false;
            Slot++;
            if (Slot != Slot.Sleep) BuildFeed();
        }

        // 잠: 과열 −12 → 고른 일기 장면 효과 → 다음 날
        public void Sleep(Memory? pick)
        {
            if (Ending != Ending.None) return;
            AddHeat(Balance.HeatSleep);
            switch (pick)
            {
                case Memory.DmWin: if (lastDmWho != null) Win(lastDmWho); break;
                case Memory.DmFail: reliefDay = Day + 1; break;
                case Memory.ReplyGood: Followers += 100; break;
                case Memory.ReplyBad: AddSus(-5); break;
                case Memory.Post: boostDay = Day + 1; break;
            }
            NextDay();
        }

        // 셧다운: 그날은 그대로 끝 (잠·일기 없이)
        public void ForceEndDay() { Busy = false; Special = null; if (Ending == Ending.None) NextDay(); }

        void NextDay()
        {
            if (!susRose) AddSus(-Balance.SusDecay);
            Cards.Clear(); // [가안] 소재 카드는 잠들면 사라진다
            if (Day >= Balance.Days) { Ending = FinalEnding(); return; }
            Day++;
            Slot = Slot.Morning;
            StartDay();
        }

        public Ending FinalEnding()
        {
            if (Sus >= 100) return Ending.Found;
            if (Followers >= Balance.FollowerGoal && Sus < Balance.ConquerSusMax) return Ending.Conquer;
            if (Perfects >= Balance.AbsorbPerfect) return Ending.Absorb;
            return Ending.Forgotten;
        }

        void Scene(Memory m) { if (!Scenes.Contains(m)) Scenes.Add(m); }

        // ---------- DM ----------

        // 처음 다섯 DM은 성공과 상관없이 상대의 반응 얼굴에서 입을 하나씩 얻는다
        public (Result r, Emo? mouth, Delta d) AnswerDm(Emo eye, Emo mouth)
        {
            var r = Judge(eye, mouth, Dm.Msg.Mood);
            Emo? got = dmCount < MouthOrder.Length ? MouthOrder[dmCount] : null;
            if (got is { } g && !Mouths.Contains(g)) Mouths.Add(g);
            dmCount++;
            Dm.R = r; Dm.Reply = Face(eye, mouth);
            DmHistory.Add(Dm);
            lastDmWho = Dm.Who;
            bool ok = r <= Result.Success;
            if (ok) Win(Dm.Who);
            Scene(ok ? Memory.DmWin : Memory.DmFail);
            float s = Dm.Who.Id != Tracker ? 0 : r == Result.Wrong ? Balance.TrackerWrongSus : r == Result.Perfect ? Balance.TrackerPerfectSus : 0;
            LastFace = Dm.Reply;
            return (r, got, Apply(0, s, Balance.HeatAct));
        }

        void Win(Person p)
        {
            int lv = Level.GetValueOrDefault(p.Id);
            if (lv >= 3) return;
            Hearts[p.Id] = Hearts.GetValueOrDefault(p.Id) + 1;
            if (Hearts[p.Id] < Balance.AffNeed[lv]) return;
            Hearts[p.Id] = 0;
            Level[p.Id] = lv + 1;
            Special = (p, lv + 1);
        }

        public void ChooseGift(int k)
        {
            if (Special is not { } sp) return;
            Decors.Add(sp.who.Gifts[k]);
            Special = null;
        }

        // ---------- 탐색 ----------

        public (Result r, Delta d, Answer newSyn) Reply(int i, Emo eye, Emo mouth)
        {
            var post = Feed[i];
            var r = Judge(eye, mouth, post.Answers, post.WantsCreepy);
            var (bf, bs) = Balance.Reply(r);
            float f = bf, s = bs;
            if (post.WantsCreepy && r == Result.Perfect) s = 0;
            if (r == Result.Near && Day >= Balance.GrowNear) f = 0;
            if (post.Holdout) s += Balance.HoldoutSus;
            if (post.Misuse != null && r <= Result.Success) s -= 5; // 오해가 풀렸다
            string face = Face(eye, mouth);
            if (post.Literal && On(Feature.Misuse) && r is Result.Wrong or Result.Creepy) misusePending.Add((post, face));
            if (post.Author != null) RegularHappy[post.Author] = r <= Result.Success;
            if (r == Result.Perfect) Perfects++;
            if (r <= Result.Success && On(Feature.Upload)) Cards.Add(new Card(post.Answers[0].Eye, post.Clue)); // 트렌드 캐치
            Scene(r <= Result.Success ? Memory.ReplyGood : Memory.ReplyBad);
            var syn = SynergyOf(eye, mouth);
            Answer newSyn = syn != null && r <= Result.Creepy && FoundSynergies.Add(syn.Name) ? syn : null;
            Replies[i] = r;
            LastFace = face;
            Busy = true;
            return (r, Apply(f, s, HeatPerAct), newSyn);
        }

        // ---------- 업로드 ----------

        public bool Overheated => Heat >= Balance.NoiseFrom && On(Feature.OverheatUpload);

        public (Result r, Delta d, bool? jackpot) Upload(int card, Emo eye, Emo mouth, Decor decor)
        {
            var c = Cards[card];
            Cards.RemoveAt(card);
            var r = Judge(eye, mouth, c.Mood);
            var (bf, bs) = Balance.Upload(r);
            float f = (r == Result.Near && Day >= Balance.GrowNear ? 0 : bf) + Balance.UploadBase, s = bs;
            if (decor != null && Decors.Remove(decor)) f += Balance.DecorBonus;
            if (f > 0) f *= 1 + 0.1f * Level.GetValueOrDefault(Influencer); // [가안] 인플루언서 특혜
            if (f > 0 && Day == boostDay) f *= 1.2f;
            bool? jackpot = null;
            bool hot = Overheated;
            if (hot)
            {
                jackpot = rng.NextDouble() < Balance.OverheatJackpot;
                if (jackpot.Value) f *= 2; else s += Balance.OverheatSus;
            }
            Scene(Memory.Post);
            LastFace = Face(eye, mouth, decor);
            Busy = true;
            return (r, Apply(f, s, Balance.HeatAct), jackpot);
        }

        // ---------- 냉각 ----------

        public Delta CoolHome() { Busy = true; return Apply(0, 0, Balance.HomeFreq - CoolBonus); }

        // 행동 칸을 쓰지 않는다. 대가: 오늘 기억 하나 삭제, 사흘 안에 또 쓰면 의심
        public Delta CoolFast()
        {
            if (FastCoolUsed) return default;
            float s = FastCoolRisky ? Balance.FastCoolSus : 0;
            lastFastCool = Day;
            if (Scenes.Count > 0) Scenes.RemoveAt(Scenes.Count - 1);
            Erased++;
            return Apply(0, s, Balance.FastCool - CoolBonus);
        }

        // ---------- 단어 해독 ----------

        public bool PageReady(int page) => Enumerable.Range(page * PageSize, PageSize).All(i => SeenWords.Contains(i) && Guess.ContainsKey(i));

        // 셋 다 맞아야 확정. 어느 게 틀렸는지는 알려 주지 않는다
        public bool CheckPage(int page)
        {
            if (!PageReady(page)) return false;
            var ids = Enumerable.Range(page * PageSize, PageSize).ToList();
            if (!ids.All(i => Guess[i] == i)) return false;
            KnownWords.UnionWith(ids);
            return true;
        }
    }
}
