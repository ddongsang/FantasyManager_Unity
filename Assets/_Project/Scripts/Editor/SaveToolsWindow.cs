using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// FantasyManager > Save Tools (first-playable spec §7): back up / restore / reset the
    /// single save slot. Restore and Reset are disabled in Play — running services hold the
    /// save in memory and would overwrite a swapped file on their next save. Backup works in
    /// Play (the game saves on every change, so the file on disk is current).
    /// </summary>
    public sealed class SaveToolsWindow : EditorWindow
    {
        private SaveBackupStore _store;
        private IReadOnlyList<SaveBackupEntry> _entries = Array.Empty<SaveBackupEntry>();
        private string _label = string.Empty;
        private string _selectedPath;
        private Vector2 _scroll;

        [MenuItem("FantasyManager/Save Tools")]
        private static void Open() => GetWindow<SaveToolsWindow>("Save Tools");

        private void OnEnable()
        {
            _store = SaveBackupStore.ForCurrentProject();
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            Refresh();
        }

        private void OnDisable() => EditorApplication.playModeStateChanged -= OnPlayModeChanged;

        private void OnFocus() => Refresh();

        private void OnPlayModeChanged(PlayModeStateChange _)
        {
            Refresh();
            Repaint();
        }

        private void Refresh()
        {
            if (_store == null) return;
            _entries = _store.List();
            bool selectionAlive = false;
            foreach (SaveBackupEntry e in _entries) selectionAlive |= e.Path == _selectedPath;
            if (!selectionAlive) _selectedPath = null;
        }

        private void OnGUI()
        {
            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;

            EditorGUILayout.LabelField("현재 세이브", EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(_store.HasSave ? _store.SavePath : "(없음 — 다음 Play가 새 세이브로 시작)",
                GUILayout.Height(EditorGUIUtility.singleLineHeight));

            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            _label = EditorGUILayout.TextField("라벨 (선택)", _label);
            using (new EditorGUI.DisabledScope(!_store.HasSave))
            {
                if (GUILayout.Button("백업", GUILayout.Width(80)))
                {
                    _store.Backup(_label);
                    _label = string.Empty;
                    Refresh();
                }
            }
            EditorGUILayout.EndHorizontal();

            if (playing) EditorGUILayout.HelpBox("Play 중에는 복원·초기화를 쓸 수 없습니다. Play 중지 후 사용하세요.", MessageType.Info);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"백업 ({_entries.Count})", EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (SaveBackupEntry e in _entries)
            {
                bool selected = e.Path == _selectedPath;
                string text = $"{e.FileName}   ({e.SizeBytes / 1024f:0.#} KB)";
                if (GUILayout.Toggle(selected, text, EditorStyles.radioButton) && !selected) _selectedPath = e.Path;
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(playing || _selectedPath == null))
            {
                if (GUILayout.Button("선택한 백업으로 복원")) RestoreSelected();
            }
            using (new EditorGUI.DisabledScope(playing || !_store.HasSave))
            {
                if (GUILayout.Button("초기화 (새 세이브)")) ResetSave();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("백업 폴더 열기"))
            {
                Directory.CreateDirectory(_store.BackupDir);
                EditorUtility.RevealInFinder(_store.BackupDir);
            }
            if (GUILayout.Button("새로고침")) Refresh();
            EditorGUILayout.EndHorizontal();
        }

        private void RestoreSelected()
        {
            string name = Path.GetFileName(_selectedPath);
            if (!EditorUtility.DisplayDialog("세이브 복원",
                    $"현재 세이브를 '{name}'(으)로 교체합니다.\n현재 세이브는 먼저 자동 백업됩니다.", "복원", "취소"))
            {
                return;
            }
            _store.Restore(_selectedPath);
            Refresh();
        }

        private void ResetSave()
        {
            if (!EditorUtility.DisplayDialog("세이브 초기화",
                    "현재 세이브를 백업 폴더로 옮깁니다(auto-before-reset).\n다음 Play는 새 세이브로 시작합니다.", "초기화", "취소"))
            {
                return;
            }
            _store.Reset();
            Refresh();
        }
    }
}
