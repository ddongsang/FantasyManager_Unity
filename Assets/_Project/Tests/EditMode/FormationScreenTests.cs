using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using CombatTuning = FantasyManager.Combat.CombatTuning;
using SimVec2 = FantasyManager.Combat.SimVec2;
using WaypointTokenId = FantasyManager.Match.WaypointTokenId;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S4 — FormationScreen (DeckEdit) without a panel or stage. The real
    /// UXML trees are instantiated (so name drift fails here), the confirm popup
    /// is a hand-built plain VisualElement tree. EditMode has no panel = no UITK
    /// event dispatch, so the tests drive the internal seams (OnTabClicked,
    /// ApplyTactic*, ModalLayer.Current) that the event callbacks forward to.
    /// </summary>
    public class FormationScreenTests
    {
        private const string FormationPath = "Assets/_Project/UI/Screens/Formation.uxml";
        private const string ItemPath = "Assets/_Project/UI/Components/LineupListItem.uxml";
        private const string RowPath = "Assets/_Project/UI/Components/TacticSlotRow.uxml";

        private string _savePath;
        private FormationScreen _screen;
        private ModalLayer _modal;
        private ToastLayer _toast;
        private int _closeCount;

        [TearDown]
        public void TearDown()
        {
            _toast?.DisposeAll();
            _modal?.DisposeAll();
            _screen?.Dispose();
            if (_savePath != null && File.Exists(_savePath)) File.Delete(_savePath);
            _savePath = null;
        }

        // ── Fixture ──────────────────────────────────────────────────────

        private static VisualElement ConfirmRoot()
        {
            var root = new VisualElement { name = "confirm-root" };
            root.Add(new Label { name = "confirm-title" });
            root.Add(new Label { name = "confirm-body" });
            root.Add(new Button { name = "confirm-cancel" });
            root.Add(new Button { name = "confirm-ok" });
            return root;
        }

        private static VisualTreeAsset Load(string path)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.IsNotNull(tree, $"UXML not found/imported: {path}");
            return tree;
        }

        private static DeckPresetData Preset(FakeGameData data, HeroInfo hero) => new()
        {
            InUse = true,
            Heroes = { LineupDefaults.CreateDefault(data, hero, -300f, 0f) },
        };

        /// <summary>Preset 0 = [w1], preset 1 = [a1], preset 2 = empty; LastUsed = 0.</summary>
        private (FormationScreen screen, IDeckPresets presets) Build(IDeckPresets presetsOverride = null,
            FormationMode mode = FormationMode.DeckEdit, int extraWarriors = 0,
            System.Action<DeckPresetData> onPrimary = null, int initialPresetIndex = -1, bool withEnemyPreset = false,
            System.Func<FakeGameData, HeroCollection, DeckPresetData> initialDraft = null,
            System.Action<DeckPresetData> onDraftChanged = null, string[] liveAllies = null, int extraArchers = 0,
            System.Func<string> leaderId = null, System.Func<string, bool> setLeader = null,
            System.Func<bool> leaderAutoReplaced = null)
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            if (withEnemyPreset)
            {
                data.Add(new EnemyPresetData
                {
                    Id = 4,
                    Slot0_CharId = MetaUiTestSupport.WarriorCharId, Slot0_PosX = 500f, Slot0_PosY = 0f,
                    Slot2_CharId = MetaUiTestSupport.ArcherCharId, Slot2_PosX = 600f, Slot2_PosY = 200f,
                });
            }
            var ids = new (string, int)[2 + extraWarriors + extraArchers];
            ids[0] = ("w1", MetaUiTestSupport.WarriorCharId);
            ids[1] = ("a1", MetaUiTestSupport.ArcherCharId);
            for (int i = 0; i < extraWarriors; i++) ids[2 + i] = ("x" + i, MetaUiTestSupport.WarriorCharId);
            for (int i = 0; i < extraArchers; i++) ids[2 + extraWarriors + i] = ("r" + i, MetaUiTestSupport.ArcherCharId);
            HeroCollection heroes = MetaUiTestSupport.Collection(ids);

            IDeckPresets presets = presetsOverride;
            if (presets == null)
            {
                _savePath = MetaUiTestSupport.TempSavePath("formation_screen");
                var save = new SaveService(_savePath);
                save.Load();
                var service = new DeckPresetService(data, save);
                service.Save(0, Preset(data, heroes.Get("w1")));
                service.Save(1, Preset(data, heroes.Get("a1")));
                service.SetLastUsed(0);
                presets = service;
            }

            _modal = new ModalLayer(new VisualElement(), ConfirmRoot);
            _toast = new ToastLayer(new VisualElement());
            _closeCount = 0;

            LogAssert.Expect(LogType.Warning, new Regex("no FormationStage")); // stage-less by design here
            _screen = new FormationScreen(new FormationScreenArgs
            {
                Mode = mode,
                Tree = Load(FormationPath),
                LineupItemTree = Load(ItemPath),
                TacticRowTree = Load(RowPath),
                Data = data,
                Heroes = heroes,
                Presets = presets,
                Stage = null,
                Modal = _modal,
                Toast = _toast,
                Close = () => _closeCount++,
                OnPrimary = onPrimary,
                InitialPresetIndex = initialPresetIndex,
                MatchSeed = 0,
                InitialDraft = initialDraft?.Invoke(data, heroes),
                OnDraftChanged = onDraftChanged,
                LiveTokens = liveAllies == null ? null : MakeTokens(liveAllies),
                LeaderId = leaderId,
                SetLeader = setLeader,
                LeaderAutoReplaced = leaderAutoReplaced,
            });
            return (_screen, presets);
        }

        private static List<(string heroId, Transform t)> MakeTokens(string[] ids)
        {
            var list = new List<(string, Transform)>();
            foreach (string id in ids) list.Add((id, null)); // stage-less: only the ids matter
            return list;
        }

        private static T RowField<T>(FormationScreen screen, int row, string name) where T : VisualElement
        {
            VisualElement r = screen.TacticList[row];
            T field = r.Q<T>(name);
            Assert.IsNotNull(field, $"{name} in row {row}");
            return field;
        }

        // ── Tabs ─────────────────────────────────────────────────────────

        [Test]
        public void LoadsLastUsedPreset_Clean()
        {
            (FormationScreen s, _) = Build();
            Assert.AreEqual(0, s.PresetIndex);
            Assert.IsTrue(s.Draft.Contains("w1"));
            Assert.IsFalse(s.Draft.IsDirty);
            Assert.IsNull(s.SelectedHeroId, "no auto-select on load (spec §8.3)");
            Assert.IsFalse(s.IsPopupOpen);
            Assert.AreEqual(1, s.NameLabelCount, "one head label per lineup pawn");
        }

        [Test]
        public void CleanTabSwitch_IsImmediate()
        {
            (FormationScreen s, _) = Build();
            s.OnTabClicked(1);
            Assert.IsFalse(_modal.HasModal);
            Assert.AreEqual(1, s.PresetIndex);
            Assert.IsTrue(s.Draft.Contains("a1"));
        }

        [Test]
        public void DirtyTabSwitch_Cancel_KeepsPreset()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f); // list → field drop → dirty
            Assert.IsTrue(s.Draft.IsDirty);

            s.OnTabClicked(1);
            Assert.IsTrue(_modal.HasModal, "confirm shown");
            _modal.Current.Cancel();

            Assert.AreEqual(0, s.PresetIndex);
            Assert.IsTrue(s.Draft.Contains("a1"));
            Assert.IsTrue(s.Draft.IsDirty);
        }

        [Test]
        public void DirtyTabSwitch_Ok_Switches()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f);

            s.OnTabClicked(1);
            _modal.Current.Confirm();

            Assert.IsFalse(_modal.HasModal);
            Assert.AreEqual(1, s.PresetIndex);
            Assert.IsFalse(s.Draft.Contains("w1"));
            Assert.IsFalse(s.Draft.IsDirty);
        }

        // ── Owned list: tap selects, drag-drop adds ──────────────────────

        [Test]
        public void Tap_NotInLineup_DoesNothing()
        {
            (FormationScreen s, _) = Build();
            s.OnOwnedHeroTapped("a1");
            Assert.IsFalse(s.Draft.Contains("a1"), "tap no longer adds (2026-10-07)");
            Assert.IsFalse(s.Draft.IsDirty);
            Assert.IsNull(s.SelectedHeroId);
            Assert.IsFalse(s.IsPopupOpen);
        }

        [Test]
        public void Tap_InLineup_Selects()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f);
            s.SelectHero(null);
            Assert.IsNull(s.SelectedHeroId);

            s.OnOwnedHeroTapped("w1");
            Assert.AreEqual("w1", s.SelectedHeroId);
            Assert.IsTrue(s.IsPopupOpen);
            Assert.AreEqual(8, s.TacticList.childCount, "popup content rebuilt for w1 (8 rows, S5)");
        }

        [Test]
        public void ListDrop_AddsAtPosition_Dirty_NoAutoSelect()
        {
            (FormationScreen s, _) = Build();

            Assert.IsTrue(s.CompleteListDrop("a1", -640f, 310f));
            LineupEntryData a1 = s.Draft.Find("a1");
            Assert.AreEqual(-640f, a1.PosX);
            Assert.AreEqual(310f, a1.PosY);
            Assert.IsNull(s.SelectedHeroId, "placement and edit entry are separate (UE 2026-07-06)");
            Assert.IsFalse(s.IsPopupOpen);
            Assert.IsTrue(s.Draft.IsDirty);
            Assert.AreEqual(2, s.NameLabelCount);
        }

        [Test]
        public void ListDrop_OutsideZone_NoChange()
        {
            (FormationScreen s, _) = Build();
            Assert.IsFalse(s.CompleteListDrop("a1", 900f, 2000f)); // §8.3: outside = rejected (no clamp)
            Assert.IsFalse(s.Draft.Contains("a1"));
            Assert.IsFalse(s.Draft.IsDirty);
            Assert.IsNull(s.SelectedHeroId);
        }

        // ── Context popup (spec §8.4) ────────────────────────────────────

        [Test]
        public void PawnClick_OpensPopup_EmptyClickCloses()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1"); // what FormationField.TokenSelected (short click) does
            Assert.IsTrue(s.IsPopupOpen);
            Assert.AreEqual("w1", s.SelectedHeroId);

            s.ClosePopup();     // what EmptyFieldClicked / ✕ / drag start do
            Assert.IsFalse(s.IsPopupOpen);
            Assert.IsNull(s.SelectedHeroId);
        }

        [Test]
        public void Esc_ClosesPopup_BeforeBackHandling()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -640f, 310f); // dirty
            s.SelectHero("a1");

            Assert.IsTrue(s.OnBackRequested());
            Assert.IsFalse(s.IsPopupOpen);
            Assert.IsFalse(_modal.HasModal, "first Esc only closes the popup");
        }

        [Test]
        public void PopupRemove_RemovesAndCloses()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -640f, 310f);
            s.SelectHero("a1");
            s.Draft.MarkClean();

            s.OnRemoveClicked(); // the popup's 제외 button
            Assert.IsFalse(s.Draft.Contains("a1"));
            Assert.IsTrue(s.Draft.IsDirty);
            Assert.IsFalse(s.IsPopupOpen);
            Assert.IsNull(s.SelectedHeroId);
            Assert.AreEqual(1, s.NameLabelCount);
        }

        [Test]
        public void StripSidewaysScroll_ThenClick_DoesNotOpenPopup()
        {
            (FormationScreen s, _) = Build();
            s.ApplyStripDown(1, "w1", new Vector2(100f, 900f));
            Assert.IsTrue(s.ApplyStripMove(1, new Vector2(130f, 898f), true), "sideways = WE scroll the strip");
            Assert.AreEqual(ListDragPhase.Scrolling, s.ListDragPhase);
            Assert.IsTrue(s.ApplyStripMove(1, new Vector2(90f, 899f), true), "keeps scrolling while held");
            Assert.AreEqual(ListDragPhase.Scrolling, s.ListDragPhase);

            Assert.IsTrue(s.ApplyStripUp(1, new Vector2(90f, 899f)), "scroll release handled");
            Assert.AreEqual(ListDragPhase.Idle, s.ListDragPhase);

            s.HandleStripClick("w1"); // the ClickEvent that follows the scroll's release
            Assert.IsFalse(s.IsPopupOpen, "a scroll is not a tap");

            // The next real tap works again.
            s.ApplyStripDown(1, "w1", new Vector2(100f, 900f));
            s.HandleStripClick("w1");
            Assert.IsTrue(s.IsPopupOpen);
        }

        [Test]
        public void StripTap_WithoutMovement_OpensPopupForLineupHero()
        {
            (FormationScreen s, _) = Build();
            s.ApplyStripDown(1, "w1", new Vector2(100f, 900f));
            Assert.IsFalse(s.ApplyStripMove(1, new Vector2(102f, 899f), true), "below threshold");
            s.HandleStripClick("w1");
            Assert.IsTrue(s.IsPopupOpen);
            Assert.AreEqual("w1", s.SelectedHeroId);
        }

        [Test]
        public void ListDrag_Start_ClosesPopup()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1");
            Assert.IsTrue(s.StartListDragForTest("a1"));
            Assert.IsFalse(s.IsPopupOpen);
        }

        [Test]
        public void ListDrop_Overlapping_StoresResolvedPosition()
        {
            (FormationScreen s, _) = Build();
            LineupEntryData w1 = s.Draft.Find("w1"); // preset pos (-300, 0)

            Assert.IsTrue(s.CompleteListDrop("a1", w1.PosX + 10f, w1.PosY));
            LineupEntryData a1 = s.Draft.Find("a1");
            float d = Vector2.Distance(new Vector2(a1.PosX, a1.PosY), new Vector2(w1.PosX, w1.PosY));
            Assert.GreaterOrEqual(d, 80f - 1e-3f, "Formation_MinSpacing fallback 80 kept");
            Assert.LessOrEqual(a1.PosX, -200f, "still inside the zone");
        }

        [Test]
        public void Relocate_OutsideZone_RemovesHero_Dirty()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -640f, 310f);
            s.SelectHero("a1"); // popup open for a1 before the relocation
            Assert.AreEqual("a1", s.SelectedHeroId);
            s.Draft.MarkClean();

            s.HandleRelocationDrop("a1", 150f, 0f, droppedOnOwnedList: false); // dragged onto the enemy side
            Assert.IsFalse(s.Draft.Contains("a1"));
            Assert.IsTrue(s.Draft.IsDirty);
            Assert.IsNull(s.SelectedHeroId, "removed hero's selection cleared");
            Assert.IsFalse(s.IsPopupOpen);
        }

        [Test]
        public void Relocate_DropOnOwnedList_RemovesHero()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -640f, 310f);
            s.Draft.MarkClean();

            // Released over the bottom strip: removed even though the ground point is inside the zone.
            s.HandleRelocationDrop("a1", -640f, 300f, droppedOnOwnedList: true);
            Assert.IsFalse(s.Draft.Contains("a1"));
            Assert.IsTrue(s.Draft.IsDirty);
        }

        [Test]
        public void Relocate_NoAutoSelect()
        {
            (FormationScreen s, _) = Build();
            s.HandleRelocationDrop("w1", -700f, -500f, droppedOnOwnedList: false);
            Assert.AreEqual(-700f, s.Draft.Find("w1").PosX);
            Assert.IsNull(s.SelectedHeroId);
            Assert.IsFalse(s.IsPopupOpen);
        }

        [Test]
        public void EscDuringRelocation_WithoutField_FallsThroughToBack()
        {
            // The screen here has no stage/field, so a live relocation can't be driven through it. The
            // Esc path is FormationField.IsRelocating → CancelDrag(restorePosition: true) — no RemoveHero,
            // no draft change, not dirty (user 2026-10-07). The restore itself is unit-tested in
            // FormationMathTests.Field_CancelDrag_RestoresPreDragPosition; end-to-end = Play Mode check.
            (FormationScreen s, _) = Build();
            Assert.IsFalse(s.OnBackRequested(), "clean + no drag + no popup → stack pops");
        }

        [Test]
        public void Relocate_InsideZone_Overlapping_Resolved()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -640f, 310f);
            LineupEntryData w1 = s.Draft.Find("w1");

            s.HandleRelocationDrop("a1", w1.PosX - 5f, w1.PosY + 5f, droppedOnOwnedList: false);
            LineupEntryData a1 = s.Draft.Find("a1");
            float d = Vector2.Distance(new Vector2(a1.PosX, a1.PosY), new Vector2(w1.PosX, w1.PosY));
            Assert.GreaterOrEqual(d, 80f - 1e-3f);

            s.HandleRelocationDrop("a1", -700f, -500f, droppedOnOwnedList: false); // free spot: kept exactly
            Assert.AreEqual(-700f, s.Draft.Find("a1").PosX);
            Assert.AreEqual(-500f, s.Draft.Find("a1").PosY);
        }

        [Test]
        public void ListDrag_Commit_AddsHero()
        {
            (FormationScreen s, _) = Build();
            Assert.IsTrue(s.StartListDragForTest("a1"));
            Assert.AreEqual(ListDragPhase.Dragging, s.ListDragPhase);

            Assert.IsTrue(s.CompleteListDrop("a1", -450f, -150f)); // what a valid PointerUp does
            Assert.IsTrue(s.Draft.Contains("a1"));
            Assert.IsNull(s.SelectedHeroId, "no auto-select after a drop");
        }

        [Test]
        public void ListDrag_EscCancels_NoDraftChange()
        {
            (FormationScreen s, _) = Build();
            Assert.IsTrue(s.StartListDragForTest("a1"));

            Assert.IsTrue(s.OnBackRequested(), "Esc consumed by the drag");
            Assert.AreEqual(ListDragPhase.Idle, s.ListDragPhase);
            Assert.IsFalse(_modal.HasModal, "no leave-confirm on the drag-cancel Esc");
            Assert.IsFalse(s.Draft.Contains("a1"));
            Assert.IsFalse(s.Draft.IsDirty);
        }

        [Test]
        public void ListDrag_HideCancels_NoDraftChange()
        {
            (FormationScreen s, _) = Build();
            Assert.IsTrue(s.StartListDragForTest("a1"));
            s.OnHide();
            Assert.AreEqual(ListDragPhase.Idle, s.ListDragPhase);
            Assert.IsFalse(s.Draft.Contains("a1"));
            Assert.IsFalse(s.Draft.IsDirty);
        }

        [Test]
        public void ListDrag_Refused_ForLineupHero_AndWhenFull()
        {
            (FormationScreen s, _) = Build(extraWarriors: 4);
            Assert.IsFalse(s.StartListDragForTest("w1"), "already in the lineup");
            Assert.AreEqual(ListDragPhase.Idle, s.ListDragPhase);

            s.CompleteListDrop("a1", -500f, 0f);
            for (int i = 0; i < 3; i++) s.CompleteListDrop("x" + i, -500f, i * 100f);
            Assert.IsFalse(s.StartListDragForTest("x3"), "lineup full");
            StringAssert.Contains("최대", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
        }

        [Test]
        public void ListDrop_LineupFull_ShowsStatus_NoAdd()
        {
            (FormationScreen s, _) = Build(extraWarriors: 4);
            // w1 is preloaded; fill to 5 with a1 + x0..x2.
            Assert.IsTrue(s.CompleteListDrop("a1", -500f, 0f));
            for (int i = 0; i < 3; i++) Assert.IsTrue(s.CompleteListDrop("x" + i, -500f, i * 100f));
            Assert.AreEqual(5, s.Draft.Count);

            Assert.IsFalse(s.CompleteListDrop("x3", -500f, 400f));
            Assert.IsFalse(s.Draft.Contains("x3"));
            Assert.AreEqual(5, s.Draft.Count);
            StringAssert.Contains("최대", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
        }

        [Test]
        public void ListDrop_InTacticEdit_ReturnsFalse()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit);
            Assert.IsFalse(s.CompleteListDrop("a1", -500f, 0f));
            Assert.IsFalse(s.Draft.Contains("a1"));
        }

        // ── TacticEdit (S6, spec §8.8) ───────────────────────────────────

        private static DeckPresetData TacticDraft(FakeGameData data, HeroCollection heroes) =>
            Preset(data, heroes.Get("w1"));

        [Test]
        public void TacticEdit_EveryEdit_ForwardsDraftCopy()
        {
            var received = new List<DeckPresetData>();
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TacticDraft,
                onDraftChanged: received.Add);
            Assert.AreEqual(0, received.Count, "loading the draft is not an edit");
            Assert.IsTrue(s.Draft.Contains("w1"));

            s.SelectHero("w1");
            Assert.IsTrue(s.IsPopupOpen);
            s.ApplyTacticToggle(RowField<Toggle>(s, 0, "slot-enabled"), false);
            Assert.AreEqual(1, received.Count, "tactic row edit forwarded");
            Assert.IsFalse(received[0].Heroes[0].TacticSlots[0].Enabled);

            Assert.IsTrue(s.ApplySlotMove(0, 1));
            Assert.AreEqual(2, received.Count, "▲▼ forwarded");

            // Each callback gets its OWN deep copy (the screen keeps editing its draft).
            Assert.AreNotSame(received[0], received[1]);
            received[1].Heroes[0].TacticSlots[0].ActionId = 999;
            Assert.AreNotEqual(999, s.Draft.Find("w1").TacticSlots[0].ActionId);
        }

        [Test]
        public void TacticEdit_Ready_DisablesAndFiresOnce_RemoveBlocked_BackOnlyClosesPopup()
        {
            int primary = 0;
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TacticDraft,
                onPrimary: _ => primary++);

            // 제외 is hidden + refused (lineup locked mid-match).
            s.SelectHero("w1");
            s.OnRemoveClicked();
            Assert.IsTrue(s.Draft.Contains("w1"));

            // Esc: popup open → close; then nothing (back is not allowed), never a confirm/close.
            Assert.IsTrue(s.OnBackRequested());
            Assert.IsFalse(s.IsPopupOpen);
            Assert.IsTrue(s.OnBackRequested());
            Assert.IsFalse(_modal.HasModal);
            Assert.AreEqual(0, _closeCount);

            // 준비 완료: disabled immediately, a second click is a no-op.
            s.OnPrimaryClicked();
            Assert.IsFalse(s.IsPrimaryEnabled);
            s.OnPrimaryClicked();
            Assert.AreEqual(1, primary);
        }

        [Test]
        public void TacticEdit_HidesTopBarAndOwnedStrip_NoLabelsWithoutLiveAllies()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TacticDraft);

            Assert.AreEqual(DisplayStyle.None, s.Root.Q("formation-top").style.display.value);
            Assert.AreEqual(DisplayStyle.None, s.Root.Q("owned-panel").style.display.value);
            Assert.AreEqual(DisplayStyle.None, s.Root.Q("btn-remove").style.display.value);
            Assert.AreEqual(0, s.NameLabelCount, "no live ally tokens → no labels (team-tactics §8.4)");
        }

        [Test]
        public void TacticEdit_NameLabels_LivingAlliesOnly_ChipOnLivingLeader()
        {
            Func<FakeGameData, HeroCollection, DeckPresetData> twoHeroDraft = (data, heroes) =>
            {
                DeckPresetData p = Preset(data, heroes.Get("w1"));
                p.Heroes.Add(LineupDefaults.CreateDefault(data, heroes.Get("a1"), -200f, 100f));
                return p;
            };

            // Both alive: two labels, chip (default Op = FocusFire) on the first hero w1.
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: twoHeroDraft,
                liveAllies: new[] { "w1", "a1" });
            Assert.AreEqual(2, s.NameLabelCount);
            Assert.AreEqual("pawn-label-w1", s.LeaderChipParent.name);
            s.Dispose();
            _screen = null;

            // Leader w1 dead (no token): no label for it, hence no chip anywhere; a1 still labelled.
            (FormationScreen s2, _) = Build(mode: FormationMode.TacticEdit, initialDraft: twoHeroDraft,
                liveAllies: new[] { "a1" });
            Assert.AreEqual(1, s2.NameLabelCount);
            Assert.IsNull(s2.LeaderChipParent, "a dead leader has no label, so no chip");
        }

        [Test]
        public void TacticEdit_SkirmishWeak_CountsOnlyLivingRanged()
        {
            Func<FakeGameData, HeroCollection, DeckPresetData> twoArchers = (data, heroes) =>
            {
                // The standard provider has no class rows → nobody is ranged; give Archer a projectile (§3.2 criterion).
                data.Add(new HeroClassData { Id = 2, ClassId = "Archer", DisplayName = "궁수", ProjectileSpeed = 1500f });
                DeckPresetData p = Preset(data, heroes.Get("a1"));
                p.Heroes.Add(LineupDefaults.CreateDefault(data, heroes.Get("r0"), -200f, 100f));
                return p;
            };

            // Both archers alive: 2 ranged → no suffix.
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: twoArchers,
                liveAllies: new[] { "a1", "r0" }, extraArchers: 1);
            CollectionAssert.Contains(s.MoveTacticLabels, "Skirmish");
            s.Dispose();
            _screen = null;

            // One archer fell: only 1 living ranged hero → "(효과 적음)" (§8.3, 2026-11-13).
            (FormationScreen s2, _) = Build(mode: FormationMode.TacticEdit, initialDraft: twoArchers,
                liveAllies: new[] { "a1" }, extraArchers: 1);
            CollectionAssert.Contains(s2.MoveTacticLabels, "Skirmish (효과 적음)");
        }

        [Test]
        public void TacticEdit_LeaderChip_StaysWhateverTheOp()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TacticDraft,
                liveAllies: new[] { "w1" });
            Assert.IsNotNull(s.LeaderChipParent);
            s.ApplyTacticChoice(move: false, "AllIn");
            Assert.IsNotNull(s.LeaderChipParent, "§8.4 2026-11-16: the leader chip does not depend on the tactic");
        }

        // ── Deck leader display (deck-leader §5.3 / §8.1 / §8.1.1 / §8.2) ─

        // TacticEdit input draft (DeckEdit builds from the stored preset instead: see DeckEditTwoHeroes).
        private static DeckPresetData TwoHeroDraft(FakeGameData data, HeroCollection heroes)
        {
            DeckPresetData p = Preset(data, heroes.Get("w1"));
            p.Heroes.Add(LineupDefaults.CreateDefault(data, heroes.Get("a1"), -200f, 100f));
            return p;
        }

        // DeckEdit with the lineup [w1, a1] (preset 0 = [w1] + a1 dropped on the field), clean.
        private FormationScreen DeckEditTwoHeroes()
        {
            (FormationScreen s, _) = Build();
            Assert.IsTrue(s.CompleteListDrop("a1", -500f, 200f));
            s.Draft.MarkClean();
            return s;
        }

        [Test]
        public void LeaderDropdown_ListsLineupInSlotOrder_ClosedBoxShowsTheNameOnly()
        {
            FormationScreen s = DeckEditTwoHeroes();
            // The standard provider has no LeaderTraitTable rows → no effect name → the hero name alone.
            CollectionAssert.AreEqual(new[] { "Warrior", "Archer" }, s.LeaderDropdownChoices);
            Assert.AreEqual("Warrior", s.LeaderDropdownValue, "no designation = first hero");
            Assert.AreEqual("Warrior", s.LeaderDropdownClosedText);
            Assert.IsTrue(s.LeaderDropdownEnabled);
        }

        [Test]
        public void LeaderDropdown_Select_SetsDraftLeader_MovesChip_Dirty()
        {
            FormationScreen s = DeckEditTwoHeroes();
            s.ApplyLeaderChoice("Archer");
            Assert.AreEqual("a1", s.Draft.LeaderHeroId);
            Assert.AreEqual("pawn-label-a1", s.LeaderChipParent.name);
            Assert.AreEqual("Archer", s.LeaderDropdownValue);
            Assert.AreEqual("Archer", s.LeaderDropdownClosedText);
            Assert.IsTrue(s.Draft.IsDirty);

            s.ApplyLeaderChoice("not-an-item"); // unknown text ignored
            Assert.AreEqual("a1", s.Draft.LeaderHeroId);
        }

        [Test]
        public void LeaderDropdown_SameCharacterTwice_SecondGetsNumberSuffix_ClosedBoxKeepsBareName()
        {
            (FormationScreen s, _) = Build(extraWarriors: 1);
            Assert.IsTrue(s.CompleteListDrop("x0", -500f, 200f));
            CollectionAssert.AreEqual(new[] { "Warrior", "Warrior (2)" }, s.LeaderDropdownChoices);
            s.ApplyLeaderChoice("Warrior (2)");
            Assert.AreEqual("x0", s.Draft.LeaderHeroId);
            Assert.AreEqual("Warrior (2)", s.LeaderDropdownValue, "the value is the unique item text");
            Assert.AreEqual("Warrior", s.LeaderDropdownClosedText);
        }

        [Test]
        public void LeaderDropdown_EmptyLineup_DisabledWithDash()
        {
            (FormationScreen s, _) = Build(initialPresetIndex: 2); // preset 2 = empty
            Assert.AreEqual(0, s.LeaderDropdownChoices.Count);
            Assert.IsFalse(s.LeaderDropdownEnabled);
            Assert.AreEqual("—", s.LeaderDropdownValue);
            Assert.IsFalse(s.DescRowVisible(2), "no lineup, no leader row");
        }

        [Test]
        public void LeaderDropdown_TacticEdit_AllHeroesListed_SelectCallsSetLeader_ThenRereadsTheMatchLeader()
        {
            string current = "w1";
            string picked = null;
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                liveAllies: new[] { "w1", "a1" }, leaderId: () => current,
                setLeader: id => { picked = id; current = id; return true; });
            CollectionAssert.AreEqual(new[] { "Warrior", "Archer" }, s.LeaderDropdownChoices);

            s.ApplyLeaderChoice("Archer");
            Assert.AreEqual("a1", picked, "TacticEdit goes through the match command, not the draft");
            Assert.IsFalse(s.Draft.IsDirty);
            Assert.AreEqual("Archer", s.LeaderDropdownValue);
            Assert.AreEqual("pawn-label-a1", s.LeaderChipParent.name);

            Assert.IsNull(_toast.LastAcceptedText, "a normal pick shows no toast");
        }

        [Test]
        public void LeaderDropdown_TacticEdit_FallenHeroListedWithSuffix_GreyOnlyInTheList_ClosedBoxNameOnly()
        {
            // w1 fell (no live token); the match leader is a1. Q-L10: the fallen hero stays in the list.
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                liveAllies: new[] { "a1" }, leaderId: () => "a1");
            CollectionAssert.AreEqual(new[] { "Warrior (쓰러짐)", "Archer" }, s.LeaderDropdownChoices, "tag-free, unique choice texts");
            Assert.AreEqual("<color=" + LeaderBarRules.FallenColorHex + ">Warrior (쓰러짐)</color>", s.LeaderDropdownListText("Warrior (쓰러짐)"));
            Assert.AreEqual("Archer", s.LeaderDropdownListText("Archer"), "a living hero is not tagged");
            Assert.AreEqual("Archer", s.LeaderDropdownValue);
            Assert.AreEqual("Archer", s.LeaderDropdownClosedText);
        }

        [Test]
        public void LeaderDropdown_TacticEdit_PickingAFallenHero_SnapsBackWithToast()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                liveAllies: new[] { "a1" }, leaderId: () => "a1", setLeader: _ => false);
            s.ApplyLeaderChoice("Warrior (쓰러짐)");
            Assert.AreEqual("Archer", s.LeaderDropdownValue, "snapped back to the current leader");
            Assert.AreEqual("pawn-label-a1", s.LeaderChipParent.name);
            Assert.AreEqual("쓰러진 영웅은 리더가 될 수 없습니다", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
        }

        [Test]
        public void LeaderDropdown_TacticEdit_RefusedPick_SnapsBackToTheMatchLeader_NoToast()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                liveAllies: new[] { "w1", "a1" }, leaderId: () => "w1", setLeader: _ => false);
            s.ApplyLeaderChoice("Archer");
            Assert.AreEqual("Warrior", s.LeaderDropdownValue);
            Assert.AreEqual("pawn-label-w1", s.LeaderChipParent.name);
            Assert.IsNull(_toast.LastAcceptedText, "a refusal other than a fallen hero is silent");
        }

        [Test]
        public void LeaderDropdown_DeckEdit_NoFallenMarking()
        {
            FormationScreen s = DeckEditTwoHeroes();
            CollectionAssert.AreEqual(new[] { "Warrior", "Archer" }, s.LeaderDropdownChoices);
            Assert.AreEqual("Archer", s.LeaderDropdownListText("Archer"));
        }

        [Test]
        public void Bar_TwoRows_DropdownsOnTop_DescriptionBelow_SaveButtonBesideBoth()
        {
            FormationScreen s = DeckEditTwoHeroes();
            VisualElement main = s.Root.Q("tactic-bar-main");
            VisualElement fields = s.Root.Q("tactic-bar-fields");
            VisualElement desc = s.Root.Q("tactic-desc");
            Assert.IsNotNull(main);
            Assert.AreSame(main, fields.parent, "the dropdown row sits in the left column");
            Assert.AreSame(main, desc.parent, "the description rows sit in the same column, below");
            Assert.Less(main.IndexOf(fields), main.IndexOf(desc));
            Assert.IsNotNull(s.Root.Q("tactic-bar-divider"));
            Assert.AreSame(fields, s.Root.Q<DropdownField>("tactic-move").parent);
            Assert.AreSame(fields, s.Root.Q<DropdownField>("tactic-op").parent);
            Assert.AreSame(fields, s.Root.Q<DropdownField>("tactic-leader").parent);
            Assert.AreSame(s.Root.Q("formation-bar"), s.Root.Q("btn-primary").parent, "the save button is a sibling of the left column");
        }

        [Test]
        public void TacticEdit_LeaderAutoReplaced_ToastsOnceOnOpen_NameOfTheNewLeader()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                liveAllies: new[] { "a1" }, leaderId: () => "a1", leaderAutoReplaced: () => true);
            Assert.AreEqual("리더가 쓰러져 Archer이(가) 리더가 됐습니다", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Success, _toast.CurrentKind);
            s.Dispose();
            _screen = null;

            (FormationScreen s2, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                liveAllies: new[] { "w1", "a1" }, leaderId: () => "w1", leaderAutoReplaced: () => false);
            Assert.IsNull(_toast.LastAcceptedText, "no toast without an automatic replacement");
        }

        [Test]
        public void Leader_PopupEffectLine_HiddenWithoutTraitData()
        {
            FormationScreen s = DeckEditTwoHeroes();
            s.SelectHero("a1"); // the standard provider has no LeaderTraitTable rows → no line
            Assert.AreEqual(string.Empty, s.PopupLeaderEffectText);
        }

        [Test]
        public void Leader_RemovingTheLeader_HandsOverToNewFirstHero_WithSuccessToast()
        {
            FormationScreen s = DeckEditTwoHeroes();
            s.ApplyLeaderChoice("Archer");    // leader = a1
            s.SelectHero("a1");
            s.OnRemoveClicked();              // remove it (popup on a1)

            Assert.AreEqual("w1", s.Draft.LeaderHeroId, "draft leader rewritten on the spot");
            Assert.AreEqual("pawn-label-w1", s.LeaderChipParent.name);
            Assert.AreEqual("리더가 Warrior(으)로 바뀌었습니다", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Success, _toast.CurrentKind);
        }

        [Test]
        public void Leader_RemovingANonLeader_NoToast()
        {
            FormationScreen s = DeckEditTwoHeroes();
            s.SelectHero("a1");
            s.OnRemoveClicked();
            Assert.IsNull(_toast.LastAcceptedText);
        }

        [Test]
        public void Leader_BarDescription_ThreeRowsInOrder_LeaderRowHiddenWithoutTraitData()
        {
            FormationScreen s = DeckEditTwoHeroes();
            Assert.IsTrue(s.DescRowVisible(0), "기동 row");
            Assert.IsTrue(s.DescRowVisible(1), "운영 row");
            Assert.IsFalse(s.DescRowVisible(2), "the standard provider has no leader trait rows → no 리더 row");
            StringAssert.Contains("ForcedMarch", s.DescRowText(0));
            StringAssert.Contains("FocusFire", s.DescRowText(1));
        }

        [Test]
        public void Leader_NoLeaderButtonOrDimLabelOrBlockInTheLayout()
        {
            FormationScreen s = DeckEditTwoHeroes();
            Assert.IsNull(s.Root.Q("btn-set-leader"));
            Assert.IsNull(s.Root.Q("leader-summary"));
            Assert.IsNotNull(s.Root.Q<DropdownField>("tactic-leader"));
            Assert.IsNotNull(s.Root.Q("hp-leader-effect"), "the popup keeps its leader-effect line");
        }

        [Test]
        public void DeckEdit_KeepsTopBar_AndDoesNotForwardEdits()
        {
            var received = new List<DeckPresetData>();
            (FormationScreen s, _) = Build(onDraftChanged: received.Add); // ignored outside TacticEdit
            Assert.AreNotEqual(DisplayStyle.None, s.Root.Q("formation-top").style.display.value);

            s.SelectHero("w1");
            s.ApplyTacticToggle(RowField<Toggle>(s, 0, "slot-enabled"), false);
            Assert.IsTrue(s.Draft.IsDirty);
            Assert.AreEqual(0, received.Count);
        }

        [Test]
        public void ListDrop_HeroAlreadyInLineup_Ignored()
        {
            (FormationScreen s, _) = Build();
            float x = s.Draft.Find("w1").PosX;

            Assert.IsFalse(s.CompleteListDrop("w1", -900f, 0f));
            Assert.AreEqual(x, s.Draft.Find("w1").PosX, "lineup heroes move on the field, not via the list");
            Assert.IsFalse(s.Draft.IsDirty);
        }

        // ── Back ─────────────────────────────────────────────────────────

        [Test]
        public void Back_Clean_NotHandled_StackPops()
        {
            (FormationScreen s, _) = Build();
            Assert.IsFalse(s.OnBackRequested()); // false → UiRoot pops the screen
            Assert.IsFalse(_modal.HasModal);
            Assert.AreEqual(0, _closeCount);
        }

        [Test]
        public void Back_Dirty_Confirm_ThenClose()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f);

            Assert.IsTrue(s.OnBackRequested());
            Assert.IsTrue(_modal.HasModal);
            Assert.AreEqual(0, _closeCount);

            _modal.Current.Confirm();
            Assert.AreEqual(1, _closeCount);
        }

        [Test]
        public void Back_Dirty_Cancel_Stays()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f);
            s.OnBackRequested();
            _modal.Current.Cancel();
            Assert.AreEqual(0, _closeCount);
            Assert.IsTrue(s.Draft.IsDirty);
        }

        // ── Tactic rows ──────────────────────────────────────────────────

        [Test]
        public void TacticEdits_TargetTheRightSlot_AndSurviveRowRebuild()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1"); // pawn click → popup
            Assert.AreEqual(8, s.TacticList.childCount); // Warrior: 2 class-default slots + 6 empty (S5)

            // Row 1 action -> "HighestHP" (id 3).
            DropdownField action = RowField<DropdownField>(s, 1, "slot-action");
            action.SetValueWithoutNotify("HighestHP");
            s.ApplyTacticDropdown(action, "HighestHP");
            Assert.AreEqual(3, s.Draft.Find("w1").TacticSlots[1].ActionId);
            Assert.AreEqual(1, s.Draft.Find("w1").TacticSlots[0].ActionId, "row 0 untouched");
            Assert.IsTrue(s.Draft.IsDirty);

            // Selection change rebuilds the rows (add a1, click it), then back to w1.
            s.CompleteListDrop("a1", -500f, 200f);
            s.SelectHero("a1");
            Assert.AreEqual("a1", s.SelectedHeroId);
            s.SelectHero("w1");

            IntegerField param = RowField<IntegerField>(s, 0, "slot-param");
            s.ApplyTacticInt(param, 40);
            Toggle toggle = RowField<Toggle>(s, 0, "slot-enabled");
            s.ApplyTacticToggle(toggle, false);

            LineupEntryData w1 = s.Draft.Find("w1");
            Assert.AreEqual(40, w1.TacticSlots[0].ConditionParam);
            Assert.IsFalse(w1.TacticSlots[0].Enabled);
            Assert.AreEqual(3, w1.TacticSlots[1].ActionId, "earlier edit kept");

            LineupEntryData a1 = s.Draft.Find("a1");
            Assert.AreNotEqual(40, a1.TacticSlots[0].ConditionParam, "other hero untouched");
        }

        [Test]
        public void TacticCondition_HpClampsParam()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1");
            IntegerField param = RowField<IntegerField>(s, 1, "slot-param"); // row 1 = HP condition (id 1)
            s.ApplyTacticInt(param, 500);
            Assert.AreEqual(100, s.Draft.Find("w1").TacticSlots[1].ConditionParam);

            DropdownField cond = RowField<DropdownField>(s, 1, "slot-condition");
            cond.SetValueWithoutNotify("Dist <=");
            s.ApplyTacticDropdown(cond, "Dist <=");
            Assert.AreEqual(2, s.Draft.Find("w1").TacticSlots[1].ConditionId);
        }

        // ── ▲▼ + 8-row padding (S5, spec §8.4) ──────────────────────────

        [Test]
        public void SlotMove_SwapsRenumbers_EdgeButtonsDisabled()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1");
            Assert.AreEqual(8, s.TacticList.childCount);
            Assert.IsFalse(RowField<Button>(s, 0, "slot-up").enabledSelf, "first ▲ disabled");
            Assert.IsTrue(RowField<Button>(s, 0, "slot-down").enabledSelf);
            Assert.IsFalse(RowField<Button>(s, 7, "slot-down").enabledSelf, "last ▼ disabled");
            Assert.IsTrue(RowField<Button>(s, 7, "slot-up").enabledSelf);

            int actionRow1 = s.Draft.Find("w1").TacticSlots[1].ActionId;
            Assert.IsTrue(s.ApplySlotMove(1, -1)); // ▲ on row 1
            LineupEntryData w1 = s.Draft.Find("w1");
            Assert.AreEqual(actionRow1, w1.TacticSlots[0].ActionId, "content swapped");
            for (int i = 0; i < 8; i++) Assert.AreEqual(i, w1.TacticSlots[i].SlotIndex);
            Assert.IsTrue(s.Draft.IsDirty, "DeckEdit: dirty");
            Assert.AreEqual(8, s.TacticList.childCount, "rows rebuilt");

            Assert.IsFalse(s.ApplySlotMove(0, -1), "edge rejected");
        }

        [Test]
        public void StripVerticalUp_StillStartsPlacementDrag()
        {
            (FormationScreen s, _) = Build();
            s.ApplyStripDown(1, "a1", new Vector2(100f, 900f));
            Assert.IsTrue(s.ApplyStripMove(1, new Vector2(102f, 870f), true));
            Assert.AreEqual(ListDragPhase.Dragging, s.ListDragPhase, "up = list → field placement");
        }

        [Test]
        public void EmptySlot_PickAction_AutoEnables_BackToNone_AutoDisables()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1");
            TacticSlotData slot5 = s.Draft.Find("w1").TacticSlots[5];
            Assert.IsFalse(slot5.Enabled, "empty slot starts disabled (2026-10-08)");
            Assert.IsFalse(RowField<Toggle>(s, 5, "slot-enabled").value);

            DropdownField action = RowField<DropdownField>(s, 5, "slot-action");
            action.SetValueWithoutNotify("Nearest");
            s.ApplyTacticDropdown(action, "Nearest");
            Assert.AreEqual(1, slot5.ActionId);
            Assert.IsTrue(slot5.Enabled, "picking an action enables the slot");
            Assert.IsTrue(RowField<Toggle>(s, 5, "slot-enabled").value, "toggle reflects it");

            // Manual toggle stays free: keep the action but disable it.
            s.ApplyTacticToggle(RowField<Toggle>(s, 5, "slot-enabled"), false);
            Assert.IsFalse(slot5.Enabled);
            action.SetValueWithoutNotify("LowestHP"); // action → action: no auto change
            s.ApplyTacticDropdown(action, "LowestHP");
            Assert.IsFalse(slot5.Enabled);

            action.SetValueWithoutNotify("없음");
            s.ApplyTacticDropdown(action, "없음");
            Assert.AreEqual(0, slot5.ActionId);
            Assert.IsFalse(slot5.Enabled, "back to 없음 disables");

            s.ApplyTacticToggle(RowField<Toggle>(s, 5, "slot-enabled"), true);
            action.SetValueWithoutNotify("없음");
            s.ApplyTacticDropdown(action, "Nearest"); // 0 → action again
            action.SetValueWithoutNotify("없음");
            s.ApplyTacticDropdown(action, "없음");     // action → 0 disables even after a manual enable
            Assert.IsFalse(slot5.Enabled);
        }

        [Test]
        public void ActionDropdown_HasNone_ForEmptySlot()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1");
            DropdownField action = RowField<DropdownField>(s, 5, "slot-action"); // padded empty slot
            Assert.AreEqual("없음", action.value);
            Assert.AreEqual("없음", action.choices[0]);
        }

        // ── Setup mode (S5, spec §8.5/§8.6) ──────────────────────────────

        [Test]
        public void Setup_OpensInitialPresetIndex_EmptyPresetAutoFills()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.Setup, initialPresetIndex: 2); // preset 2 = empty
            Assert.AreEqual(2, s.PresetIndex);
            Assert.AreEqual(2, s.Draft.Count, "AutoFill = collection's first heroes (w1, a1)");
            Assert.IsFalse(s.Draft.IsDirty);
        }

        [Test]
        public void Setup_TabSwitch_ImmediateReload_NoConfirm_NotDirty()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.Setup);
            s.CompleteListDrop("a1", -640f, 310f); // transient edit
            s.OnTabClicked(1);
            Assert.IsFalse(_modal.HasModal, "Setup never confirms a tab switch");
            Assert.AreEqual(1, s.PresetIndex);
            Assert.IsTrue(s.Draft.Contains("a1"));
            Assert.IsFalse(s.Draft.Contains("w1"));
            Assert.IsFalse(s.Draft.IsDirty);
        }

        [Test]
        public void Setup_TabReload_KeepsEnemyPreview()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.Setup, withEnemyPreset: true);
            Assert.AreEqual(2, s.EnemyPreviewCount, "preset 4: slots 0 and 2");
            Assert.AreEqual(1 + 2, s.NameLabelCount, "w1 + 2 enemy labels");

            s.OnTabClicked(1);
            Assert.AreEqual(2, s.EnemyPreviewCount, "enemy preview survives the ally reload");
            Assert.AreEqual(1 + 2, s.NameLabelCount, "a1 + 2 enemy labels");
        }

        [Test]
        public void Setup_StartBattle_ZeroHeroes_Refused()
        {
            DeckPresetData received = null;
            (FormationScreen s, _) = Build(mode: FormationMode.Setup, onPrimary: d => received = d);
            s.Draft.Remove("w1");
            s.OnPrimaryClicked();
            Assert.IsNull(received);
            StringAssert.Contains("1명 이상", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
        }

        [Test]
        public void Setup_StartBattle_PassesDraftCopy_AndRemembersTab()
        {
            DeckPresetData received = null;
            (FormationScreen s, IDeckPresets presets) = Build(mode: FormationMode.Setup, onPrimary: d => received = d,
                initialPresetIndex: 1);
            s.CompleteListDrop("w1", -640f, 310f); // transient edit is part of the battle draft

            s.OnPrimaryClicked();

            Assert.IsNotNull(received);
            Assert.AreEqual(2, received.Heroes.Count);
            Assert.AreNotSame(s.Draft.Heroes[0], received.Heroes[0], "a deep copy");
            Assert.AreEqual(1, presets.LastUsedIndex, "SetLastUsed(current tab)");
            Assert.AreEqual(1, presets.Get(1).Heroes.Count, "the preset itself is NOT saved");
        }

        [Test]
        public void Setup_StartBattle_OnAutoFillTab_DoesNotSetLastUsed()
        {
            DeckPresetData received = null;
            (FormationScreen s, IDeckPresets presets) = Build(mode: FormationMode.Setup, onPrimary: d => received = d,
                initialPresetIndex: 2); // empty preset → AutoFill
            Assert.AreEqual(0, presets.LastUsedIndex);

            s.OnPrimaryClicked();

            Assert.IsNotNull(received, "battle still starts with the AutoFill draft");
            Assert.AreEqual(0, presets.LastUsedIndex, "an empty/AutoFill tab is never remembered");
            Assert.IsFalse(presets.IsValid(2), "and nothing is saved");
        }

        [Test]
        public void Setup_ZeroSlotPresetEntry_LoadsClassDefaults()
        {
            // A stored entry with an EMPTY slot list (= class default, §8.7) must open with the
            // class rows + padding, exactly what MatchAssembler would have used for that entry.
            var preset = new DeckPresetData { InUse = true };
            preset.Heroes.Add(new LineupEntryData { HeroId = "w1", PosX = -300f, PosY = 0f });
            var presets = new FixedPresets(preset);

            (FormationScreen s, _) = Build(presets, mode: FormationMode.Setup, initialPresetIndex: 0);

            List<TacticSlotData> slots = s.Draft.Find("w1").TacticSlots;
            Assert.AreEqual(8, slots.Count);
            Assert.IsFalse(LineupDefaults.IsEmptySlot(slots[0]));
            Assert.IsFalse(LineupDefaults.IsEmptySlot(slots[1]));
            Assert.IsTrue(LineupDefaults.IsEmptySlot(slots[2]));
        }

        /// <summary>IDeckPresets serving one fixed valid preset at index 0.</summary>
        private sealed class FixedPresets : IDeckPresets
        {
            private readonly DeckPresetData _preset;
            public FixedPresets(DeckPresetData preset) => _preset = preset;

            public int MaxPresets => 3;
            public int LastUsedIndex => 0;
            public DeckPresetData Get(int index) => index == 0 ? _preset.DeepCopy() : new DeckPresetData();
            public bool IsValid(int index) => index == 0;
            public void Save(int index, DeckPresetData preset) { }
            public void SetLastUsed(int index) { }
            public event Action Changed { add { } remove { } }
        }

        [Test]
        public void Setup_Back_Confirm_ThenClose()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.Setup);
            Assert.IsTrue(s.OnBackRequested());
            Assert.IsTrue(_modal.HasModal);
            _modal.Current.Confirm();
            Assert.AreEqual(1, _closeCount, "Close = SceneFlow.LoadLobby in the Match scene");
        }

        // ── Team tactic bar (team-tactics §8) ────────────────────────────

        [Test]
        public void TacticBar_ShowsDraftTactics_AndTwoLineDescription()
        {
            (FormationScreen s, _) = Build();
            // No TeamInstructionData in the fake provider → enum-name fallback (None excluded).
            CollectionAssert.AreEqual(new[] { "ForcedMarch", "Skirmish (효과 적음)", "Phalanx" }, s.MoveTacticLabels,
                "warrior-only lineup: Skirmish carries the suffix (§8.3)");
            CollectionAssert.DoesNotContain(s.OpTacticLabels, "None");
            Assert.AreEqual("ForcedMarch", s.MoveTacticShown);
            Assert.AreEqual("FocusFire", s.OpTacticShown);
            Assert.IsTrue(s.DescRowVisible(0) && s.DescRowVisible(1));
            Assert.IsNotEmpty(s.DescRowText(0));
            Assert.IsNotEmpty(s.DescRowText(1));
        }

        [Test]
        public void TacticBar_Change_UpdatesDraft_Dirty_AndNotifiesInTacticEdit()
        {
            DeckPresetData applied = null;
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, onDraftChanged: d => applied = d,
                initialDraft: (data, heroes) => Preset(data, heroes.Get("w1")));

            s.ApplyTacticChoice(move: true, "Phalanx");
            Assert.AreEqual("Phalanx", s.Draft.MoveTactic);
            Assert.AreEqual("Phalanx", applied.MoveTactic, "TacticEdit live apply (OnDraftChanged → ApplyPlayerTactics)");

            s.ApplyTacticChoice(move: false, "LastStand");
            Assert.AreEqual("LastStand", applied.OpTactic);

            applied = null;
            s.ApplyTacticChoice(move: false, "LastStand"); // same value: no change, no notify
            Assert.IsNull(applied);
            s.ApplyTacticChoice(move: true, "not-a-label"); // unknown label ignored
            Assert.AreEqual("Phalanx", s.Draft.MoveTactic);
        }

        [Test]
        public void TacticBar_DeckEdit_ChangeMarksDirty()
        {
            (FormationScreen s, _) = Build();
            Assert.IsFalse(s.Draft.IsDirty);
            s.ApplyTacticChoice(move: false, "AllIn");
            Assert.IsTrue(s.Draft.IsDirty);
            StringAssert.Contains("AllIn", s.DescRowText(1));
        }

        [Test]
        public void TacticBar_LeaderChip_AlwaysOnFirstHeroLabel()
        {
            (FormationScreen s, _) = Build();
            Assert.AreEqual("pawn-label-w1", s.LeaderChipParent.name);

            s.ApplyTacticChoice(move: false, "Preserve");
            Assert.AreEqual("pawn-label-w1", s.LeaderChipParent.name, "any Op keeps the chip (2026-11-16)");

            s.ApplyTacticChoice(move: false, "FocusFire");
            Assert.AreEqual("pawn-label-w1", s.LeaderChipParent.name);
        }

        // ── Save ─────────────────────────────────────────────────────────

        [Test]
        public void Save_ZeroHeroes_Rejected()
        {
            (FormationScreen s, IDeckPresets presets) = Build();
            s.OnTabClicked(2); // empty preset, clean switch
            Assert.AreEqual(0, s.Draft.Count);

            s.OnPrimaryClicked();

            Assert.IsFalse(presets.IsValid(2));
            StringAssert.Contains("1명 이상", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
        }

        [Test]
        public void Save_Success_MarksClean_AndStores()
        {
            (FormationScreen s, IDeckPresets presets) = Build();
            s.CompleteListDrop("a1", -500f, 200f);
            Assert.IsTrue(s.Draft.IsDirty);

            s.OnPrimaryClicked();

            Assert.IsFalse(s.Draft.IsDirty);
            Assert.AreEqual("저장했습니다.", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Success, _toast.CurrentKind);
            Assert.AreEqual(2, presets.Get(0).Heroes.Count);
        }

        [Test]
        public void Save_RejectedByStore_StaysDirty_ShowsError()
        {
            (FormationScreen s, _) = Build(new RejectingPresets(PresetSeed()));
            s.CompleteListDrop("a1", -500f, 200f);

            LogAssert.Expect(LogType.Error, new Regex("saving preset 0 failed"));
            s.OnPrimaryClicked();

            Assert.IsTrue(s.Draft.IsDirty);
            StringAssert.Contains("실패", _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
        }

        // ── Waypoint editing (map-terrain §7.2, M4b) ─────────────────────
        // TacticEdit input draft = the shared TwoHeroDraft (deck-leader section above).

        private const string DeckEditHint = "보유 영웅을 위로 끌어 필드에 배치하세요 · 영웅 클릭 = 전술 편집";
        private const string TacticEditHint = "영웅을 클릭해 전술을 편집하세요";
        private const string PickHint1 = "땅을 눌러 경유 지점 ①을 찍으세요 · Esc/우클릭 = 끝내기";
        private const string PickHint2 = "땅을 눌러 경유 지점 ②를 찍으세요 · Esc/우클릭 = 끝내기";
        private const string PickHint1Touch = "땅을 눌러 경유 지점 ①을 찍으세요 · 다른 영웅 탭 = 끝내기";

        [Test]
        public void Route_PickFlow_ContinuesAtSecond_AutoFinishes_MarksDirty_ButtonLabels()
        {
            (FormationScreen s, _) = Build();
            s.UseTouchHint = false;
            s.SelectHero("w1");
            Assert.AreEqual("경로 찍기", s.RoutePickButtonText);
            Assert.IsFalse(s.RouteClearEnabled, "nothing to clear yet");

            s.OnRoutePickClicked();
            Assert.IsTrue(s.IsRoutePickActive);
            Assert.AreEqual("w1", s.RoutePickHeroId);
            Assert.IsFalse(s.IsPopupOpen, "the popup closes when the pick mode starts");
            Assert.AreEqual(PickHint1, s.FieldHintText, "L2: the hint line carries the instruction (no toast)");
            Assert.IsNull(_toast.LastAcceptedText, "L2: no pick toast");
            Assert.IsFalse(s.Draft.IsDirty, "starting the mode alone is not an edit");

            Assert.IsTrue(s.PlaceWaypoint(new SimVec2(100f, 50f)));
            Assert.IsTrue(s.Draft.IsDirty);
            Assert.IsTrue(s.IsRoutePickActive, "one point: still picking");
            Assert.AreEqual(PickHint2, s.FieldHintText, "the hint names the next number");

            Assert.IsTrue(s.PlaceWaypoint(new SimVec2(200f, -50f)));
            Assert.IsFalse(s.IsRoutePickActive, "2 points = the mode ends by itself");
            Assert.AreEqual(DeckEditHint, s.FieldHintText, "auto end restores the normal hint");
            Assert.AreEqual(2, s.Draft.WaypointCountOf("w1"));
            Assert.IsFalse(s.PlaceWaypoint(new SimVec2(0f, 0f)), "no mode, no point");

            s.SelectHero("w1");
            Assert.AreEqual("지우고 다시 찍기", s.RoutePickButtonText, "2 points: the button restarts the route");
            Assert.IsTrue(s.RouteClearEnabled);
        }

        [Test]
        public void Route_RepickWithTwoPoints_DeletesBothThenStartsAtFirst()
        {
            (FormationScreen s, _) = Build();
            s.UseTouchHint = false;
            s.Draft.AddWaypoint("w1", 1f, 1f);
            s.Draft.AddWaypoint("w1", 2f, 2f);
            s.Draft.MarkClean();

            s.SelectHero("w1");
            s.OnRoutePickClicked();

            Assert.AreEqual(0, s.Draft.WaypointCountOf("w1"));
            Assert.IsTrue(s.Draft.IsDirty, "the deletion is a draft edit");
            Assert.IsTrue(s.IsRoutePickActive);
            Assert.AreEqual(PickHint1, s.FieldHintText);
        }

        [Test]
        public void Route_PlacedPoint_IsNormalizedIntoTheArena()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1");
            s.OnRoutePickClicked();

            s.PlaceWaypoint(new SimVec2(99999f, -99999f));

            WaypointData p = s.Draft.WaypointsOf("w1")[0];
            Assert.AreEqual(CombatTuning.DefaultArenaHalfX, p.X, "§4.3: the screen shows the clamped spot");
            Assert.AreEqual(-CombatTuning.DefaultArenaHalfY, p.Y);
        }

        [Test]
        public void Route_ClearButton_RemovesAllPoints_AndDirties()
        {
            (FormationScreen s, _) = Build();
            s.Draft.AddWaypoint("w1", 1f, 1f);
            s.Draft.MarkClean();
            s.SelectHero("w1");
            Assert.IsTrue(s.RouteClearEnabled);

            s.OnRouteClearClicked();

            Assert.AreEqual(0, s.Draft.WaypointCountOf("w1"));
            Assert.IsTrue(s.Draft.IsDirty);
            Assert.IsFalse(s.RouteClearEnabled);
        }

        [Test]
        public void Route_Esc_EndsPickModeFirst_BeforePopupAndBack()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.IsTrue(s.IsRoutePickActive);

            Assert.IsTrue(s.OnBackRequested(), "Esc consumed by the pick mode");
            Assert.IsFalse(s.IsRoutePickActive);
            Assert.AreEqual(0, _closeCount);
            Assert.IsFalse(s.OnBackRequested(), "second Esc: clean DeckEdit pops as before");
        }

        [Test]
        public void Route_PickMode_EndsOnTabSwitch_AndWhenItsHeroLeavesTheLineup()
        {
            (FormationScreen s, _) = Build();
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            s.OnTabClicked(1); // clean draft: switches at once
            Assert.IsFalse(s.IsRoutePickActive, "a reload ends the mode");

            s.SelectHero("a1");
            s.OnRoutePickClicked();
            Assert.IsTrue(s.IsRoutePickActive);
            s.HandleRelocationDrop("a1", 0f, 0f, droppedOnOwnedList: true); // removed from the lineup
            Assert.IsFalse(s.IsRoutePickActive);
        }

        [Test]
        public void Route_MarkerClick_SelectsMarker_NoPopup_DeletesNothing()
        {
            (FormationScreen s, _) = Build();
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.Draft.AddWaypoint("w1", 20f, 20f);
            s.Draft.MarkClean();

            s.OnTokenSelected(WaypointTokenId.Make("w1", 0));

            Assert.AreEqual("w1", s.SelectedMarkerHeroId);
            Assert.AreEqual(0, s.SelectedMarkerIndex);
            Assert.IsTrue(s.MarkerDeleteVisible);
            Assert.IsFalse(s.IsPopupOpen, "M3b: no hero popup");
            Assert.IsNull(s.SelectedHeroId);
            Assert.AreEqual(2, s.Draft.WaypointCountOf("w1"), "nothing is deleted");
            Assert.IsFalse(s.Draft.IsDirty);

            s.OnTokenSelected(WaypointTokenId.Make("w1", 0)); // same marker again keeps it
            Assert.AreEqual(0, s.SelectedMarkerIndex);
            Assert.IsTrue(s.MarkerDeleteVisible);

            s.OnTokenSelected(WaypointTokenId.Make("w1", 1)); // another marker moves the selection
            Assert.AreEqual(1, s.SelectedMarkerIndex);
        }

        [Test]
        public void Route_MarkerClick_ClosesAnOpenPopup()
        {
            (FormationScreen s, _) = Build();
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.SelectHero("w1");
            Assert.IsTrue(s.IsPopupOpen);

            s.OnTokenSelected(WaypointTokenId.Make("w1", 0));

            Assert.IsFalse(s.IsPopupOpen);
            Assert.AreEqual("w1", s.SelectedMarkerHeroId);
        }

        [Test]
        public void Route_MarkerClick_MissingPointOrDeadHero_Ignored()
        {
            var received = new List<DeckPresetData>();
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                onDraftChanged: received.Add, liveAllies: new[] { "a1" });
            s.Draft.AddWaypoint("w1", 5f, 5f); // dead hero
            s.Draft.AddWaypoint("a1", 6f, 6f);

            s.OnTokenSelected(WaypointTokenId.Make("w1", 0));
            Assert.IsNull(s.SelectedMarkerHeroId, "dead hero in TacticEdit");
            s.OnTokenSelected(WaypointTokenId.Make("a1", 1));
            Assert.IsNull(s.SelectedMarkerHeroId, "point 2 does not exist");
            s.OnTokenSelected(WaypointTokenId.Make("a1", 0));
            Assert.AreEqual("a1", s.SelectedMarkerHeroId);
        }

        [Test]
        public void Route_DeleteButton_RemovesSelectedPoint_SecondShiftsDown_Dirty_Deselects()
        {
            (FormationScreen s, _) = Build();
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.Draft.AddWaypoint("w1", 20f, 20f);
            s.Draft.MarkClean();
            s.OnTokenSelected(WaypointTokenId.Make("w1", 0));

            s.OnMarkerDeleteClicked();

            Assert.AreEqual(1, s.Draft.WaypointCountOf("w1"));
            Assert.AreEqual(20f, s.Draft.WaypointsOf("w1")[0].X, "② became ①");
            Assert.IsTrue(s.Draft.IsDirty);
            Assert.IsNull(s.SelectedMarkerHeroId);
            Assert.IsFalse(s.MarkerDeleteVisible);

            s.OnMarkerDeleteClicked(); // nothing selected: nothing
            Assert.AreEqual(1, s.Draft.WaypointCountOf("w1"));

            s.OnTokenSelected(WaypointTokenId.Make("w1", 1)); // ② is gone
            Assert.IsNull(s.SelectedMarkerHeroId);
        }

        [Test]
        public void Route_DeleteButton_SecondPoint_LeavesFirst()
        {
            (FormationScreen s, _) = Build();
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.Draft.AddWaypoint("w1", 20f, 20f);
            s.OnTokenSelected(WaypointTokenId.Make("w1", 1));

            s.OnMarkerDeleteClicked();

            Assert.AreEqual(1, s.Draft.WaypointCountOf("w1"));
            Assert.AreEqual(10f, s.Draft.WaypointsOf("w1")[0].X);
        }

        [Test]
        public void Route_DeleteButton_TacticEdit_AppliesAtOnce()
        {
            var received = new List<DeckPresetData>();
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                onDraftChanged: received.Add, liveAllies: new[] { "a1" });
            s.Draft.AddWaypoint("a1", 6f, 6f);
            s.OnTokenSelected(WaypointTokenId.Make("a1", 0));
            Assert.AreEqual(0, received.Count);

            s.OnMarkerDeleteClicked();

            Assert.AreEqual(0, s.Draft.WaypointCountOf("a1"));
            Assert.AreEqual(1, received.Count, "TacticEdit: applied at once");
        }

        [Test]
        public void Route_MarkerDeselect_OnEveryPath()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f); // lineup = [w1, a1]
            s.Draft.AddWaypoint("w1", 10f, 10f);
            string marker = WaypointTokenId.Make("w1", 0);

            s.OnTokenSelected(marker);
            s.OnTokenSelected("a1"); // pawn click
            Assert.IsNull(s.SelectedMarkerHeroId, "pawn click");
            s.ClosePopup();

            s.OnTokenSelected(marker);
            s.OnEmptyFieldClickedForTest(); // empty ground
            Assert.IsNull(s.SelectedMarkerHeroId, "empty ground");

            s.OnTokenSelected(marker);
            s.OnTokenDragStarted("w1"); // pawn drag start
            Assert.IsNull(s.SelectedMarkerHeroId, "pawn drag");
            s.ClosePopup();

            s.OnTokenSelected(marker);
            s.OnTokenDragStarted(WaypointTokenId.Make("w1", 1)); // another marker's drag leaves it
            Assert.IsNotNull(s.SelectedMarkerHeroId);
            s.OnTokenDragStarted(marker); // its own drag
            Assert.IsNull(s.SelectedMarkerHeroId, "own marker drag");

            s.OnTokenSelected(marker);
            s.OnRouteClearClicked(); // 지우기 (nothing selected hero: still deselects)
            Assert.IsNull(s.SelectedMarkerHeroId, "지우기");

            s.OnTokenSelected(marker);
            s.OnHide();
            Assert.IsNull(s.SelectedMarkerHeroId, "hide");

            s.OnTokenSelected(marker);
            s.Draft.MarkClean(); // a dirty DeckEdit draft would ask for a confirm instead of reloading
            s.OnTabClicked(1); // reload
            Assert.IsNull(s.SelectedMarkerHeroId, "tab reload");
            Assert.IsFalse(s.MarkerDeleteVisible);
        }

        [Test]
        public void Route_MarkerDeselect_WhenHeroLeavesOrPointVanishes()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f);
            s.Draft.AddWaypoint("a1", 10f, 10f);
            s.OnTokenSelected(WaypointTokenId.Make("a1", 0));
            s.HandleRelocationDrop("a1", 0f, 0f, droppedOnOwnedList: true); // a1 leaves the lineup
            Assert.IsNull(s.SelectedMarkerHeroId, "hero left");

            s.Draft.AddWaypoint("w1", 1f, 1f);
            s.OnTokenSelected(WaypointTokenId.Make("w1", 0));
            s.Draft.ClearWaypoints("w1"); // the point vanishes behind the screen's back
            s.HandleMarkerDrop("w1", 0, new SimVec2(0f, 0f)); // any redraw path validates
            Assert.IsNull(s.SelectedMarkerHeroId, "point gone");
        }

        [Test]
        public void Route_Esc_Order_PickMode_ThenMarkerDeselect_ThenBack()
        {
            (FormationScreen s, _) = Build();
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.Draft.MarkClean();
            s.OnTokenSelected(WaypointTokenId.Make("w1", 0));

            Assert.IsTrue(s.OnBackRequested(), "Esc deselects the marker");
            Assert.IsNull(s.SelectedMarkerHeroId);
            Assert.AreEqual(0, _closeCount);
            Assert.IsFalse(s.OnBackRequested(), "second Esc: clean DeckEdit pops as before");

            // Pick mode ends before the marker deselect (a marker click ends the mode, so set the selection back afterwards).
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.IsTrue(s.IsRoutePickActive);
            Assert.IsTrue(s.OnBackRequested());
            Assert.IsFalse(s.IsRoutePickActive);
        }

        [Test]
        public void Route_MarkerClickDuringPickMode_EndsModeAndSelectsMarker()
        {
            (FormationScreen s, _) = Build();
            s.UseTouchHint = false;
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.Draft.MarkClean();
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.IsTrue(s.IsRoutePickActive);
            Assert.AreEqual(PickHint2, s.FieldHintText, "one point exists: the hint names ②");

            s.OnTokenSelected(WaypointTokenId.Make("w1", 0));

            Assert.IsFalse(s.IsRoutePickActive);
            Assert.AreEqual("w1", s.SelectedMarkerHeroId);
            Assert.IsTrue(s.MarkerDeleteVisible);
            Assert.IsFalse(s.IsPopupOpen);
            Assert.AreEqual(1, s.Draft.WaypointCountOf("w1"), "nothing is deleted");
            Assert.AreEqual(DeckEditHint, s.FieldHintText, "the normal hint is back");
        }

        [Test]
        public void Route_PopupChips_AreGone()
        {
            (FormationScreen s, _) = Build();
            Assert.IsNull(s.Root.Q<Button>("btn-route-chip-1"));
            Assert.IsNull(s.Root.Q<Button>("btn-route-chip-2"));
            Assert.IsNotNull(s.Root.Q<Button>("btn-marker-delete"));
        }

        [Test]
        public void Route_PickMode_DragStartOnAnotherHero_EndsMode_OwnPawnKeepsIt()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f); // lineup = [w1, a1]
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.IsTrue(s.IsRoutePickActive);

            s.OnTokenDragStarted("w1"); // the routed hero's own pawn
            Assert.IsTrue(s.IsRoutePickActive, "L1: own pawn keeps the mode");

            s.OnTokenDragStarted(WaypointTokenId.Make("w1", 0)); // a marker drag never ends it
            Assert.IsTrue(s.IsRoutePickActive);

            s.OnTokenDragStarted("a1"); // another hero's pawn
            Assert.IsFalse(s.IsRoutePickActive, "L1: another hero's drag ends the mode");
            Assert.AreEqual(DeckEditHint, s.FieldHintText);
        }

        // ── Field hint (map-terrain §7.2 ✅L2) ───────────────────────────

        [Test]
        public void Hint_DeckEdit_NormalText()
        {
            (FormationScreen s, _) = Build();
            Assert.AreEqual(DeckEditHint, s.FieldHintText);
        }

        [Test]
        public void Hint_TacticEdit_NormalText_AndPickHintRestoresIt()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft, liveAllies: new[] { "w1", "a1" });
            s.UseTouchHint = false;
            Assert.AreEqual(TacticEditHint, s.FieldHintText);

            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.AreEqual(PickHint1, s.FieldHintText);
            s.OnBackRequested();
            Assert.AreEqual(TacticEditHint, s.FieldHintText);
        }

        [Test]
        public void Hint_TouchVariant_NamesTheTapInsteadOfEscAndRightClick()
        {
            (FormationScreen s, _) = Build();
            s.UseTouchHint = true;
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.AreEqual(PickHint1Touch, s.FieldHintText);
        }

        [Test]
        public void Hint_RestoredOnEveryEndPath()
        {
            // 1) Esc
            (FormationScreen s, _) = Build();
            s.UseTouchHint = false;
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.AreEqual(PickHint1, s.FieldHintText);
            s.OnBackRequested();
            Assert.AreEqual(DeckEditHint, s.FieldHintText, "Esc / right click");

            // 2) another pawn selected
            s.CompleteListDrop("a1", -500f, 200f);
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            s.OnTokenSelected("a1");
            Assert.AreEqual(DeckEditHint, s.FieldHintText, "another pawn clicked");

            // 3) preset tab reload
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.AreEqual(PickHint1, s.FieldHintText);
            s.Draft.MarkClean();
            s.OnTabClicked(1);
            Assert.AreEqual(DeckEditHint, s.FieldHintText, "tab switch reload");

            // 4) the routed hero leaves the lineup
            s.SelectHero("a1");
            s.OnRoutePickClicked();
            s.HandleRelocationDrop("a1", 0f, 0f, droppedOnOwnedList: true);
            Assert.AreEqual(DeckEditHint, s.FieldHintText, "hero removed");

            // 5) hide (another screen on top)
            s.Draft.MarkClean();
            s.OnTabClicked(0);
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.AreEqual(PickHint1, s.FieldHintText);
            s.OnHide();
            Assert.AreEqual(DeckEditHint, s.FieldHintText, "hide");
        }

        // ── Live route redraw while dragging (map-terrain §7.3 ✅M2) ─────

        [Test]
        public void LiveDrag_RedrawsOncePerChangedDragVersion_AndLeavesTheDraftAlone()
        {
            (FormationScreen s, _) = Build();
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.Draft.AddWaypoint("w1", 20f, 20f);
            s.Draft.MarkClean();
            string marker = WaypointTokenId.Make("w1", 1);

            s.PollLiveDragCore(null, 1, new SimVec2(0f, 0f)); // no drag live: nothing
            Assert.AreEqual(0, s.LiveRedrawCount);

            s.PollLiveDragCore(marker, 1, new SimVec2(300f, 40f));
            s.PollLiveDragCore(marker, 1, new SimVec2(300f, 40f)); // same frame / same counter: coalesced
            s.PollLiveDragCore(marker, 1, new SimVec2(310f, 40f));
            Assert.AreEqual(1, s.LiveRedrawCount);

            s.PollLiveDragCore(marker, 2, new SimVec2(310f, 40f)); // the field applied another move
            Assert.AreEqual(2, s.LiveRedrawCount);

            Assert.AreEqual(20f, s.Draft.WaypointsOf("w1")[1].X, "the draft changes only on the drop");
            Assert.IsFalse(s.Draft.IsDirty);
        }

        [Test]
        public void LiveDrag_PawnDrag_RedrawsOnlyHeroesWithPoints_NoNormalizeNoDraftChange()
        {
            (FormationScreen s, _) = Build();
            s.CompleteListDrop("a1", -500f, 200f);
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.Draft.MarkClean();

            s.ApplyLiveDrag("a1", new SimVec2(-100f, 0f)); // a1 has no route: no line to move
            Assert.AreEqual(0, s.LiveRedrawCount);

            s.ApplyLiveDrag("w1", new SimVec2(-99999f, 99999f)); // far outside: still fine (display start is arena-clamped)
            Assert.AreEqual(1, s.LiveRedrawCount);
            Assert.AreEqual(10f, s.Draft.WaypointsOf("w1")[0].X);
            Assert.IsFalse(s.Draft.IsDirty);
        }

        [Test]
        public void Route_MarkerDrop_MovesPointToTheSnappedSpot()
        {
            (FormationScreen s, _) = Build();
            s.Draft.AddWaypoint("w1", 10f, 10f);
            s.Draft.AddWaypoint("w1", 20f, 20f);
            s.Draft.MarkClean();

            s.OnTokenMoved(WaypointTokenId.Make("w1", 1), 300f, -40f);
            Assert.AreEqual(300f, s.Draft.WaypointsOf("w1")[1].X);
            Assert.AreEqual(-40f, s.Draft.WaypointsOf("w1")[1].Y);
            Assert.AreEqual(10f, s.Draft.WaypointsOf("w1")[0].X, "the other point is untouched");
            Assert.IsTrue(s.Draft.IsDirty);

            s.Draft.MarkClean();
            s.OnTokenMoved(WaypointTokenId.Make("w1", 7), 1f, 1f); // unknown index: nothing
            Assert.IsFalse(s.Draft.IsDirty);
        }

        [Test]
        public void Route_PawnClickDuringPickMode_EndsModeAndSelectsThatPawn()
        {
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                liveAllies: new[] { "w1", "a1" });
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.IsTrue(s.IsRoutePickActive);

            s.OnTokenSelected("a1"); // another pawn

            Assert.IsFalse(s.IsRoutePickActive);
            Assert.AreEqual("a1", s.SelectedHeroId);
            Assert.IsTrue(s.IsPopupOpen);
        }

        [Test]
        public void Route_TacticEdit_EditsApplyAtOnce_DeadHeroCannotBeRouted()
        {
            var received = new List<DeckPresetData>();
            (FormationScreen s, _) = Build(mode: FormationMode.TacticEdit, initialDraft: TwoHeroDraft,
                onDraftChanged: received.Add, liveAllies: new[] { "a1" }); // w1 is dead (no live token)

            // Living hero: pick + place → OnDraftChanged at once with the point in the copy.
            s.SelectHero("a1");
            s.OnRoutePickClicked();
            s.PlaceWaypoint(new SimVec2(300f, 0f));
            Assert.AreEqual(1, received.Count);
            Assert.AreEqual(1, received[0].Heroes[1].Waypoints.Count);

            // A marker drag works in TacticEdit (pawns are locked, markers are not).
            s.OnTokenMoved(WaypointTokenId.Make("a1", 0), 400f, 10f);
            Assert.AreEqual(2, received.Count);
            Assert.AreEqual(400f, received[1].Heroes[1].Waypoints[0].X);

            // Dead hero: no pick mode, no marker edits.
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            Assert.IsFalse(s.IsRoutePickActive);
            s.Draft.AddWaypoint("w1", 5f, 5f);
            int before = received.Count;
            s.OnTokenMoved(WaypointTokenId.Make("w1", 0), 9f, 9f);
            s.OnTokenSelected(WaypointTokenId.Make("w1", 0));
            Assert.AreEqual(before, received.Count);
            Assert.AreEqual(5f, s.Draft.WaypointsOf("w1")[0].X);
            Assert.AreEqual(1, s.Draft.WaypointCountOf("w1"));
        }

        [Test]
        public void Route_SavedWithThePreset_AndReloaded()
        {
            (FormationScreen s, IDeckPresets presets) = Build();
            s.SelectHero("w1");
            s.OnRoutePickClicked();
            s.PlaceWaypoint(new SimVec2(100f, 50f));
            s.OnPrimaryClicked(); // 저장

            Assert.IsFalse(s.Draft.IsDirty);
            DeckPresetData stored = presets.Get(0);
            Assert.AreEqual(1, stored.Heroes[0].Waypoints.Count);
            Assert.AreEqual(100f, stored.Heroes[0].Waypoints[0].X);
        }

        private static DeckPresetData PresetSeed()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            return Preset(data, MetaUiTestSupport.MakeHero("w1", MetaUiTestSupport.WarriorCharId));
        }

        /// <summary>IDeckPresets whose Save silently rejects (like an out-of-range index).</summary>
        private sealed class RejectingPresets : IDeckPresets
        {
            private readonly DeckPresetData _seed;
            public RejectingPresets(DeckPresetData seed) => _seed = seed;

            public int MaxPresets => 3;
            public int LastUsedIndex => 0;
            public DeckPresetData Get(int index) => index == 0 ? _seed.DeepCopy() : new DeckPresetData();
            public bool IsValid(int index) => false;
            public void Save(int index, DeckPresetData preset) { }
            public void SetLastUsed(int index) { }
            public event Action Changed { add { } remove { } }
        }
    }
}
