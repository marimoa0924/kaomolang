using System.Linq;
using NUnit.Framework;

namespace Kaomoji.Tests
{
    public class GameStateTests
    {
        static GameState New() => new GameState(seed: 1);

        static void AnswerDm(GameState s) => s.AnswerDm(s.Dm.Msg.Mood, Emo.Neutral);

        static Emo Far(Answer[] ans) => GameData.Feelings.First(e => ans.All(a => GameData.MoodOf(a.Eye) != GameData.MoodOf(e)));

        // 한 시간대: 피드 글 모두에 답하고 결과창을 닫는다
        static void Explore(GameState s, bool right = true)
        {
            for (int i = 0; i < s.Feed.Count && s.Ending == Ending.None; i++)
                s.Reply(i, right ? s.Feed[i].Answers[0].Eye : Far(s.Feed[i].Answers), Emo.Neutral);
            s.EndAction();
        }

        static void PlayDay(GameState s, bool right = true)
        {
            if (s.Dm.R == null) AnswerDm(s);
            if (s.Special != null) s.ChooseGift(0);
            // 과열이 높으면 고향 주파수로 식힌다 (안 식히면 3일차에 셧다운)
            while (s.Slot != Slot.Sleep && s.Ending == Ending.None)
                if (s.Heat >= 60 && s.On(Feature.HomeFreq)) { s.CoolHome(); s.EndAction(); }
                else Explore(s, right);
            if (s.Ending == Ending.None) s.Sleep(null);
        }

        [Test]
        public void JudgeTable()
        {
            Assert.AreEqual(Result.Perfect, GameState.Judge(Emo.Joy, Emo.Joy, Emo.Joy));
            Assert.AreEqual(Result.Success, GameState.Judge(Emo.Joy, Emo.Neutral, Emo.Joy));
            Assert.AreEqual(Result.Creepy, GameState.Judge(Emo.Joy, Emo.Sad, Emo.Joy));
            Assert.AreEqual(Result.Near, GameState.Judge(Emo.Shy, Emo.Joy, Emo.Joy));
            Assert.AreEqual(Result.Near, GameState.Judge(Emo.Neutral, Emo.Joy, Emo.Surprise));
            Assert.AreEqual(Result.Wrong, GameState.Judge(Emo.Sad, Emo.Joy, Emo.Joy));
            var obsess = new[] { GameData.Syn("집착") };
            Assert.AreEqual(Result.Perfect, GameState.Judge(Emo.Surprise, Emo.Sad, obsess, wantsCreepy: true));
            Assert.AreEqual("=(^▽^)=", GameData.Face(Emo.Joy, Emo.Joy, GameData.Paw));
        }

        [Test]
        public void ActionsWaitForDmAndResultWindow()
        {
            var s = New();
            Assert.IsFalse(s.CanAct);
            AnswerDm(s);
            s.ChooseGift(0); // 첫 성공 = 호감 레벨업 선물
            Assert.IsTrue(s.CanAct);
            Assert.AreEqual(3, s.Feed.Count);
            Assert.IsTrue(s.Feed[0].Mention); // 멘션이 맨 위
            s.Reply(0, Emo.Joy, Emo.Neutral);
            Assert.AreEqual(Slot.Morning, s.Slot); // 결과창을 닫아야 시간이 흐른다
            s.EndAction();
            Assert.AreEqual(Slot.Afternoon, s.Slot);
        }

        [Test]
        public void FirstFiveDmsGiveMouthsInOrder()
        {
            var s = New();
            for (int d = 0; d < 6; d++) PlayDay(s);
            CollectionAssert.AreEqual(new[] { Emo.Neutral }.Concat(GameData.MouthOrder), s.Mouths);
        }

        [Test]
        public void TrendCatchMakesCardsFromDayTwoAndTheyExpire()
        {
            var s = New();
            PlayDay(s);
            Assert.AreEqual(0, s.Cards.Count);
            AnswerDm(s);
            if (s.Special != null) s.ChooseGift(0);
            Explore(s);
            Assert.AreEqual(3, s.Cards.Count);
            var card = s.Cards[0];
            var (r, d, _) = s.Upload(0, card.Mood, Emo.Neutral, null);
            Assert.AreEqual(Result.Success, r);
            Assert.AreEqual(Balance.UploadBase + 120, d.F);
            s.EndAction();
            Explore(s);
            s.Sleep(null);
            Assert.AreEqual(0, s.Cards.Count); // [가안] 잠들면 사라진다
        }

        [Test]
        public void HeatCrossesSeventyOnDayTwoThenShutdownThenCollapse()
        {
            var s = New();
            PlayDay(s);
            Assert.Less(s.Heat, Balance.NoiseFrom);
            PlayDay(s);
            Assert.IsNotNull(s.NoiseMsg);
            s.Heat = 98;
            AnswerDm(s);
            Assert.IsTrue(s.BrokeDown && s.JustShutDown && s.OutburstNews);
            Assert.AreEqual(Balance.HeatMaxAfterShut, s.HeatMax);
            Assert.AreEqual(Balance.ShutSus, s.Sus);
            int day = s.Day;
            s.ForceEndDay();
            Assert.AreEqual(day + 1, s.Day);
            s.Heat = 118;
            AnswerDm(s);
            Assert.AreEqual(Ending.Collapse, s.Ending);
        }

        [Test]
        public void FastCoolErasesMemoryAndRepeatRaisesSuspicion()
        {
            var s = New();
            s.Unlocks[Feature.FastCool] = new Unlock(1, true);
            AnswerDm(s);
            s.Heat = 60;
            Assert.AreEqual(1, s.Scenes.Count);
            var d = s.CoolFast();
            Assert.AreEqual(-45, d.H);
            Assert.AreEqual(0, s.Scenes.Count);
            Assert.AreEqual(1, s.Erased);
            Assert.AreEqual(0, d.S);
            Assert.AreEqual(Slot.Morning, s.Slot); // 행동 칸을 쓰지 않는다
            Assert.AreEqual(0, s.CoolFast().H); // 하루 한 번
            PlayDay(s);
            s.Heat = 60;
            AnswerDm(s);
            Assert.AreEqual(Balance.FastCoolSus, s.CoolFast().S);
        }

        [Test]
        public void HomeFrequencyUsesSlot()
        {
            var s = New();
            AnswerDm(s);
            s.Heat = 50;
            Assert.AreEqual(Balance.HomeFreq, s.CoolHome().H);
            s.EndAction();
            Assert.AreEqual(Slot.Afternoon, s.Slot);
        }

        [Test]
        public void TrackerDmMovesSuspicion()
        {
            var s = New();
            while (s.Dm.Who.Id != GameData.Tracker && s.Ending == Ending.None) PlayDay(s);
            Assert.AreEqual(10, s.Day);
            float sus = s.Sus;
            var mood = s.Dm.Msg.Mood;
            s.AnswerDm(GameData.Feelings.First(e => GameData.MoodOf(e) != GameData.MoodOf(mood)), Emo.Neutral);
            Assert.AreEqual(sus + Balance.TrackerWrongSus, s.Sus);
        }

        [Test]
        public void DmLevelUpGivesGiftChoice()
        {
            var s = New();
            AnswerDm(s); // 1번 성공 → 호감 1
            Assert.IsNotNull(s.Special);
            Assert.IsFalse(s.CanAct);
            s.ChooseGift(1);
            Assert.AreEqual(GameData.People[0].Gifts[1], s.Decors.Single());
            Assert.IsTrue(s.CanAct);
        }

        [Test]
        public void TutorialDefersSpecialEvent()
        {
            var s = New();
            s.Tutorial = true;
            AnswerDm(s);
            Assert.IsNotNull(s.Special);
            Assert.IsTrue(s.CanAct); // 튜토리얼 중엔 특수 이벤트가 막지 않는다
            s.Tutorial = false;
            Assert.IsFalse(s.CanAct);
        }

        [Test]
        public void WordPagesConfirmOnlyWhenAllThreeRight()
        {
            var s = New();
            s.SeenWords.UnionWith(new[] { 0, 1, 2 });
            s.Guess[0] = 0; s.Guess[1] = 2; s.Guess[2] = 1;
            Assert.IsTrue(s.PageReady(0));
            Assert.IsFalse(s.CheckPage(0));
            Assert.AreEqual(0, s.KnownWords.Count);
            s.Guess[1] = 1; s.Guess[2] = 2;
            Assert.IsTrue(s.CheckPage(0));
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2 }, s.KnownWords);
            CollectionAssert.Contains(GameData.WordsIn("엄마가 오늘 또 왔어").ToList(), 3);
        }

        [Test]
        public void HoldoutsAfterHalfConquest()
        {
            var s = New();
            for (int d = 0; d < 7; d++) PlayDay(s);
            AnswerDm(s);
            if (s.Special != null) s.ChooseGift(0);
            s.Followers = Balance.FollowerGoal; // 8일차 하루 동안 줄어도 절반은 넘게
            PlayDay(s);
            Assert.AreEqual(9, s.Day);
            AnswerDm(s);
            int i = s.Feed.FindIndex(p => p.Holdout);
            Assert.GreaterOrEqual(i, 0);
            float sus = s.Sus;
            s.Reply(i, s.Feed[i].Answers[0].Eye, Emo.Neutral);
            Assert.AreEqual(sus + Balance.HoldoutSus, s.Sus);
        }

        [Test]
        public void EndingOrder()
        {
            var s = New();
            s.Followers = Balance.FollowerGoal; s.Sus = 69;
            Assert.AreEqual(Ending.Conquer, s.FinalEnding());
            s.Sus = 70;
            Assert.AreEqual(Ending.Forgotten, s.FinalEnding());
            s.Perfects = Balance.AbsorbPerfect;
            Assert.AreEqual(Ending.Absorb, s.FinalEnding());
            var g = New();
            for (int d = 0; d < Balance.Days && g.Ending == Ending.None; d++) PlayDay(g);
            Assert.AreNotEqual(Ending.None, g.Ending);
        }

        [Test]
        public void UnlocksCsv()
        {
            var t = GameData.ParseUnlocks("# 주석\nWords,4,1\nFastCool,8,0\nNope,1,1\n");
            Assert.AreEqual(4, t[Feature.Words].Day);
            Assert.IsFalse(t[Feature.FastCool].On);
            Assert.AreEqual(GameData.UnlockTable[Feature.Upload].Day, t[Feature.Upload].Day);
        }

        [Test]
        public void PostsUseEmojiAndHaveIds()
        {
            foreach (var p in GameData.Pool.Concat(GameData.Uneasy).Concat(GameData.Story.SelectMany(d => d)))
            {
                Assert.IsNotNull(p.Id);
                Assert.IsTrue(p.Text.Any(c => char.IsSurrogate(c) || c > 0x2000), p.Plain);
            }
        }
    }
}
