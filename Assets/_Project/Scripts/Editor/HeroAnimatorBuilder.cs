using System.Collections.Generic;
using FantasyManager.Core;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Generates the shared hero AnimatorController (AC_Hero) and one AnimatorOverrideController
    /// per class (hero-visuals §6.1/§6.2/§6.4). Menu: FantasyManager/Art/Build Hero Animators.
    /// Idempotent: existing assets are rewritten in place (GUIDs / catalog references survive).
    /// If any clip name of the table is missing from the animation FBXs, NOTHING is written.
    /// </summary>
    public static class HeroAnimatorBuilder
    {
        /// <summary>Per-class clip names (hero-visuals §6.4). Warrior's row doubles as the base controller's clips.</summary>
        public sealed class ClassClips
        {
            public readonly string ClassName;
            public readonly string Idle;
            public readonly string Move;
            public readonly string Attack;
            public readonly string Attack2;

            public ClassClips(string className, string idle, string move, string attack, string attack2)
            {
                ClassName = className;
                Idle = idle;
                Move = move;
                Attack = attack;
                Attack2 = attack2;
            }
        }

        // Hero-visuals §6.4 clip table. Edit a row and re-run the menu to retune a class.
        public static readonly ClassClips[] Classes =
        {
            new ClassClips("Warrior", "Idle_A", "Walking_A", "Melee_1H_Attack_Chop", "Melee_1H_Attack_Slice_Diagonal"),
            new ClassClips("Archer", "Ranged_Bow_Idle", "Walking_A", "Ranged_Bow_Release", "Ranged_Bow_Release"),
            new ClassClips("Mage", "Idle_A", "Walking_A", "Ranged_Magic_Shoot", "Ranged_Magic_Spellcasting"),
            new ClassClips("Rogue", "Idle_B", "Walking_A", "Melee_Dualwield_Attack_Stab", "Melee_Dualwield_Attack_Slice"),
            new ClassClips("Healer", "Idle_A", "Walking_A", "Ranged_Magic_Spellcasting", "Ranged_Magic_Shoot"),
        };

        // Class-independent clips.
        public const string HitClip = "Hit_A";
        public const string DodgeLeftClip = "Dodge_Left";
        public const string DodgeRightClip = "Dodge_Right";
        public const string DeathClip = "Death_A";

        // Parameter / state / tag names. HeroModel (Match asmdef, which Editor cannot reference)
        // mirrors these; HeroAnimatorBuilderTests asserts both sides agree.
        public const string ParamMoving = "Moving";
        public const string ParamAttack = "Attack";
        public const string ParamAttack2 = "Attack2";
        public const string ParamHit = "Hit";
        public const string ParamDodgeL = "DodgeL";
        public const string ParamDodgeR = "DodgeR";
        public const string ParamDead = "Dead";
        // combat-baseline §13: float speed multipliers (default 1) wired to the Attack/Attack2 and Hit states.
        public const string ParamAttackSpeed = "AttackSpeed";
        public const string ParamHitSpeed = "HitSpeed";
        public const string StateDeath = "Death";
        public const string TagAttack = "Attack";
        public const string TagReact = "React";

        // Skills spec §13.1: the two skill trigger/state pairs. The state holds a placeholder clip that NO other
        // base state uses (an AOC overrides by original clip); HeroModel replaces it per hero at runtime.
        public const string ParamSkillGenetic = "SkillGenetic";
        public const string ParamSkillClass = "SkillClass";
        public const string StateSkillGenetic = "SkillGenetic";
        public const string StateSkillClass = "SkillClass";
        public const string GeneticSkillBaseClipName = "Melee_Unarmed_Attack_Kick";
        public const string ClassSkillBaseClipName = "Melee_Unarmed_Attack_Punch_A";

        public const string AnimatorFolder = KayKitImportPostprocessor.Root + "Animators";
        public const string ControllerPath = AnimatorFolder + "/AC_Hero.controller";

        public static readonly string[] AnimationFbxPaths =
        {
            KayKitImportPostprocessor.Root + "Animations/Rig_Medium_General.fbx",
            KayKitImportPostprocessor.Root + "Animations/Rig_Medium_MovementBasic.fbx",
            KayKitImportPostprocessor.Root + "Animations/Rig_Medium_MovementAdvanced.fbx",
            KayKitImportPostprocessor.Root + "Animations/Rig_Medium_CombatMelee.fbx",
            KayKitImportPostprocessor.Root + "Animations/Rig_Medium_CombatRanged.fbx",
        };

        public static string OverridePath(string className) => $"{AnimatorFolder}/AOC_{className}.overrideController";

        /// <summary>Every clip name the table references (deduplicated, stable order).</summary>
        public static List<string> RequiredClipNames()
        {
            var names = new List<string>();
            void Add(string n) { if (!string.IsNullOrEmpty(n) && !names.Contains(n)) names.Add(n); }
            foreach (ClassClips c in Classes)
            {
                Add(c.Idle); Add(c.Move); Add(c.Attack); Add(c.Attack2);
            }
            Add(HitClip); Add(DodgeLeftClip); Add(DodgeRightClip); Add(DeathClip);
            Add(GeneticSkillBaseClipName); Add(ClassSkillBaseClipName);
            return names;
        }

        /// <summary>
        /// Skill placeholder clips (§13.1) that collide with another base state's clip, or with each other.
        /// An AOC override is keyed by the ORIGINAL clip, so a shared clip would silently swap another state
        /// too. Empty = safe. Build() refuses to write while this is non-empty (Error).
        /// </summary>
        public static List<string> FindSkillClipOverlaps()
        {
            var problems = new List<string>();
            var used = new Dictionary<string, string>(); // clip name -> first state using it
            void Use(string clip, string state)
            {
                if (used.TryGetValue(clip, out string first)) problems.Add($"clip '{clip}' used by both '{first}' and '{state}'");
                else used.Add(clip, state);
            }

            ClassClips baseRow = Classes[0];
            Use(baseRow.Idle, "Idle");
            if (baseRow.Move != baseRow.Idle) Use(baseRow.Move, "Move");
            Use(baseRow.Attack, "Attack");
            Use(baseRow.Attack2, "Attack2");
            Use(HitClip, "Hit");
            Use(DodgeLeftClip, "DodgeL");
            Use(DodgeRightClip, "DodgeR");
            Use(DeathClip, StateDeath);
            Use(GeneticSkillBaseClipName, StateSkillGenetic);
            Use(ClassSkillBaseClipName, StateSkillClass);
            return problems;
        }

        /// <summary>Clip sub-assets of the animation FBXs by name (previews skipped; first FBX wins on duplicates).</summary>
        public static Dictionary<string, AnimationClip> LoadClips()
        {
            var found = new Dictionary<string, AnimationClip>();
            foreach (string path in AnimationFbxPaths)
            {
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is not AnimationClip clip || clip.name.StartsWith("__preview__")) continue;
                    if (!found.ContainsKey(clip.name)) found.Add(clip.name, clip);
                }
            }
            return found;
        }

        /// <summary>Names from the table that no animation FBX contains (empty = table is valid).</summary>
        public static List<string> FindMissingClipNames(Dictionary<string, AnimationClip> clips = null)
        {
            clips ??= LoadClips();
            var missing = new List<string>();
            foreach (string name in RequiredClipNames())
            {
                if (!clips.ContainsKey(name)) missing.Add(name);
            }
            return missing;
        }

        [MenuItem("FantasyManager/Art/Build Hero Animators")]
        public static void Build()
        {
            Dictionary<string, AnimationClip> clips = LoadClips();
            List<string> missing = FindMissingClipNames(clips);
            if (missing.Count > 0)
            {
                Log.Error($"HeroAnimatorBuilder: {missing.Count} clip(s) not found in the animation FBXs — nothing written. " +
                    $"Missing: {string.Join(", ", missing)}");
                return;
            }

            List<string> overlaps = FindSkillClipOverlaps();
            if (overlaps.Count > 0)
            {
                Log.Error($"HeroAnimatorBuilder: skill placeholder clip overlap — nothing written. {string.Join("; ", overlaps)}");
                return;
            }

            EnsureFolder();
            AnimatorController controller = BuildController(clips);
            foreach (ClassClips cls in Classes) BuildOverride(cls, controller, clips);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Log.Info($"HeroAnimatorBuilder: wrote AC_Hero + {Classes.Length} override controllers to {AnimatorFolder}.");
        }

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(AnimatorFolder))
                AssetDatabase.CreateFolder(KayKitImportPostprocessor.Root.TrimEnd('/'), "Animators");
        }

        private static AnimatorController BuildController(Dictionary<string, AnimationClip> clips)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            // Wipe contents but keep the asset itself (GUID + AOC references stay valid).
            for (int i = controller.parameters.Length - 1; i >= 0; i--) controller.RemoveParameter(i);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState s in sm.states) sm.RemoveState(s.state);
            foreach (AnimatorStateTransition t in sm.anyStateTransitions) sm.RemoveAnyStateTransition(t);
            foreach (AnimatorTransition t in sm.entryTransitions) sm.RemoveEntryTransition(t);

            controller.AddParameter(ParamMoving, AnimatorControllerParameterType.Bool);
            controller.AddParameter(ParamAttack, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(ParamAttack2, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(ParamHit, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(ParamDodgeL, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(ParamDodgeR, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(ParamDead, AnimatorControllerParameterType.Bool);
            controller.AddParameter(ParamSkillGenetic, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(ParamSkillClass, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = ParamAttackSpeed, type = AnimatorControllerParameterType.Float, defaultFloat = 1f,
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = ParamHitSpeed, type = AnimatorControllerParameterType.Float, defaultFloat = 1f,
            });

            // Base clips = the Warrior row; each AOC swaps them per class (override is keyed by original clip).
            ClassClips baseRow = Classes[0];
            AnimatorState idle = sm.AddState("Idle", new Vector3(300, 0));
            AnimatorState move = sm.AddState("Move", new Vector3(300, 60));
            AnimatorState attack = sm.AddState("Attack", new Vector3(300, 140));
            AnimatorState attack2 = sm.AddState("Attack2", new Vector3(300, 200));
            AnimatorState hit = sm.AddState("Hit", new Vector3(300, 260));
            AnimatorState dodgeL = sm.AddState("DodgeL", new Vector3(300, 320));
            AnimatorState dodgeR = sm.AddState("DodgeR", new Vector3(300, 380));
            AnimatorState death = sm.AddState(StateDeath, new Vector3(300, 440));
            AnimatorState skillGenetic = sm.AddState(StateSkillGenetic, new Vector3(300, 500));
            AnimatorState skillClass = sm.AddState(StateSkillClass, new Vector3(300, 560));

            idle.motion = clips[baseRow.Idle];
            move.motion = clips[baseRow.Move];
            attack.motion = clips[baseRow.Attack];
            attack2.motion = clips[baseRow.Attack2];
            hit.motion = clips[HitClip];
            dodgeL.motion = clips[DodgeLeftClip];
            dodgeR.motion = clips[DodgeRightClip];
            death.motion = clips[DeathClip];
            skillGenetic.motion = clips[GeneticSkillBaseClipName];
            skillClass.motion = clips[ClassSkillBaseClipName];

            // §13.3/§13.5: per-state playback speed from float parameters (default 1 = natural speed).
            attack.speedParameterActive = true;
            attack.speedParameter = ParamAttackSpeed;
            attack2.speedParameterActive = true;
            attack2.speedParameter = ParamAttackSpeed;
            hit.speedParameterActive = true;
            hit.speedParameter = ParamHitSpeed;

            attack.tag = TagAttack;
            attack2.tag = TagAttack;
            skillGenetic.tag = TagAttack; // a cast is not interrupted by Hit / Dodge (HeroModel.CanReact skips Attack-tagged states)
            skillClass.tag = TagAttack;
            hit.tag = TagReact;
            dodgeL.tag = TagReact;
            dodgeR.tag = TagReact;

            sm.defaultState = idle;

            // Idle <-> Move by the Moving bool.
            AddCondTransition(idle, move, ParamMoving, true);
            AddCondTransition(move, idle, ParamMoving, false);

            // One-shots: Any State + trigger (and not Dead, so a corpse is never interrupted); exit by time to
            // Idle or Move by the Moving bool. All one-shots re-enter themselves: a trigger set while its own state
            // plays is consumed immediately instead of lingering and replaying when the clip ends (V1 review M1).
            AddAnyStateTrigger(sm, attack, ParamAttack, selfReentry: true);
            AddAnyStateTrigger(sm, attack2, ParamAttack2, selfReentry: true);
            AddAnyStateTrigger(sm, hit, ParamHit, selfReentry: true);
            AddAnyStateTrigger(sm, dodgeL, ParamDodgeL, selfReentry: true);
            AddAnyStateTrigger(sm, dodgeR, ParamDodgeR, selfReentry: true);
            AddAnyStateTrigger(sm, skillGenetic, ParamSkillGenetic, selfReentry: true); // same rules as Attack (§13.1)
            AddAnyStateTrigger(sm, skillClass, ParamSkillClass, selfReentry: true);
            foreach (AnimatorState s in new[] { attack, attack2, hit, dodgeL, dodgeR, skillGenetic, skillClass })
                AddExitToLocomotion(s, idle, move);

            // Death: Any State + Dead=true, single entry, no exit (last frame holds).
            AnimatorStateTransition toDeath = sm.AddAnyStateTransition(death);
            toDeath.AddCondition(AnimatorConditionMode.If, 0f, ParamDead);
            toDeath.hasExitTime = false;
            toDeath.hasFixedDuration = true;
            toDeath.duration = 0.1f;
            toDeath.canTransitionToSelf = false;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void AddCondTransition(AnimatorState from, AnimatorState to, string param, bool value)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, param);
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = 0.1f;
        }

        private static void AddAnyStateTrigger(AnimatorStateMachine sm, AnimatorState to, string trigger, bool selfReentry)
        {
            AnimatorStateTransition t = sm.AddAnyStateTransition(to);
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            t.AddCondition(AnimatorConditionMode.IfNot, 0f, ParamDead);
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = 0.05f;
            t.canTransitionToSelf = selfReentry;
        }

        // §6.1 "exit time → Idle/Move": straight back to Move when still moving (no Idle flash in between, review L3).
        private static void AddExitToLocomotion(AnimatorState from, AnimatorState idle, AnimatorState move)
        {
            AddExit(from, move, AnimatorConditionMode.If);
            AddExit(from, idle, AnimatorConditionMode.IfNot);
        }

        private static void AddExit(AnimatorState from, AnimatorState to, AnimatorConditionMode moving)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.AddCondition(moving, 0f, ParamMoving);
            t.hasExitTime = true;
            t.exitTime = 0.95f;
            t.hasFixedDuration = true;
            t.duration = 0.1f;
        }

        private static void BuildOverride(ClassClips cls, AnimatorController controller, Dictionary<string, AnimationClip> clips)
        {
            string path = OverridePath(cls.ClassName);
            var aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
            if (aoc == null)
            {
                aoc = new AnimatorOverrideController();
                AssetDatabase.CreateAsset(aoc, path);
            }
            aoc.runtimeAnimatorController = controller;

            // original (base) clip name -> this class's replacement clip name
            ClassClips baseRow = Classes[0];
            var map = new Dictionary<string, string>
            {
                { baseRow.Idle, cls.Idle },
                { baseRow.Move, cls.Move },
                { baseRow.Attack, cls.Attack },
                { baseRow.Attack2, cls.Attack2 },
            };

            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            aoc.GetOverrides(overrides);
            for (int i = 0; i < overrides.Count; i++)
            {
                AnimationClip original = overrides[i].Key;
                AnimationClip replacement = map.TryGetValue(original.name, out string name) ? clips[name] : null; // null = keep original
                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(original, replacement);
            }
            aoc.ApplyOverrides(overrides);
            EditorUtility.SetDirty(aoc);
        }
    }
}
