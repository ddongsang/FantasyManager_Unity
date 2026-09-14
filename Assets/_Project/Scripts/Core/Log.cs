using UnityEngine;

namespace FantasyManager.Core
{
    /// <summary>
    /// Category logger wrapper — replaces raw Debug.Log (CLAUDE.md).
    /// Two tiers:
    ///  - Always-on (Info/Warn/Error): compiled in all builds (incl. release →
    ///    Player.log). These are the release-surviving milestones/problems, and
    ///    the future telemetry sink (v2) routes off this tier.
    ///  - Verbose categories (General/Combat/Match/Genetics/Hero): compile-
    ///    stripped outside Editor + Development builds — zero cost in release,
    ///    auto-on in the Editor (no manual define needed).
    /// See docs/specs/project-foundation.md §6 + §14 (telemetry sink backlog).
    /// </summary>
    public static class Log
    {
        // ── Always-on tier ──────────────────────────────────────────────
        public static void Info(string m) => Debug.Log(m);
        public static void Warn(string m) => Debug.LogWarning(m);
        public static void Error(string m) => Debug.LogError(m);

        // ── Verbose tier (Editor + Development builds only) ──────────────
        // Conditional is fully qualified so we don't pull `using System.Diagnostics;`
        // (its `Debug` type collides with `UnityEngine.Debug`).
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void General(string m) => Debug.Log($"[General] {m}");

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Combat(string m) => Debug.Log($"[Combat] {m}");

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Match(string m) => Debug.Log($"[Match] {m}");

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Genetics(string m) => Debug.Log($"[Genetics] {m}");

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Hero(string m) => Debug.Log($"[Hero] {m}");
    }
}
