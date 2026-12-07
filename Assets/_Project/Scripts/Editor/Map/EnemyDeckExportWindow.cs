using System;
using System.Collections.Generic;
using FantasyManager.Data;
using UnityEditor;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// FantasyManager > Map > Export Enemy Deck (map-terrain §10.1, ✅M6-D2): snapshots one of the save's deck presets
    /// into <c>EnemyDeckTable.json</c> through <see cref="EnemyDeckExporter"/>. Same approach as
    /// <see cref="SaveToolsWindow"/>: the save is read from disk every time (works in Edit and Play mode — the game saves on every
    /// change, so the file is current); no save / unreadable → info box, button disabled. No game-code coupling.
    /// </summary>
    public sealed class EnemyDeckExportWindow : EditorWindow
    {
        private SaveBackupStore _store;
        private SaveData _save;
        private EnemyDeckGameData _gameData;
        private string _loadProblem;

        private string[] _labels = Array.Empty<string>();
        private List<int> _presetIndices = new List<int>();
        private int _selectedPreset = -1;   // index into SaveData.DeckPresets (kept across refreshes; -1 = none)
        private bool _selectionInitialized;
        private string _deckName = string.Empty;

        private string _resultText;
        private MessageType _resultType = MessageType.None;

        [MenuItem("FantasyManager/Map/Export Enemy Deck")]
        private static void Open() => GetWindow<EnemyDeckExportWindow>("Export Enemy Deck");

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

        // Re-reads the save + game data and rebuilds the dropdown (the selected preset is kept when it is still usable).
        private void Refresh()
        {
            if (_store == null) return;

            _save = null;
            _loadProblem = null;
            if (!_store.HasSave)
                _loadProblem = "세이브 파일이 없습니다. 게임을 한 번 실행해 세이브를 만든 뒤 사용하세요.";
            else if (!EnemyDeckExporter.TryReadSave(_store.SavePath, out _save, out string error))
                _loadProblem = $"세이브를 읽지 못했습니다 — {error}";

            _gameData = EnemyDeckGameData.Load();

            _presetIndices = _save != null ? EnemyDeckExporter.UsablePresetIndices(_save) : new List<int>();
            _labels = new string[_presetIndices.Count];
            for (int k = 0; k < _presetIndices.Count; k++) _labels[k] = EnemyDeckExporter.PresetLabel(_save, _presetIndices[k], _gameData);

            // The selection is never switched silently: the first usable preset is picked once (initial state); afterwards a
            // preset that is no longer usable CLEARS the selection (the user must choose again — §10.1).
            if (!_selectionInitialized && _presetIndices.Count > 0)
            {
                _selectedPreset = _presetIndices[0];
                _selectionInitialized = true;
            }
            else if (!_presetIndices.Contains(_selectedPreset))
            {
                _selectedPreset = -1;
            }
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("세이브", EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(_store.HasSave ? _store.SavePath : "(없음)", GUILayout.Height(EditorGUIUtility.singleLineHeight));

            if (_loadProblem != null)
            {
                EditorGUILayout.HelpBox(_loadProblem, MessageType.Info);
            }
            else if (_presetIndices.Count == 0)
            {
                EditorGUILayout.HelpBox("사용 중인 덱 프리셋이 없습니다. DeckEdit에서 덱을 저장한 뒤 사용하세요.", MessageType.Info);
            }

            bool listed = _loadProblem == null && _presetIndices.Count > 0;
            using (new EditorGUI.DisabledScope(!listed))
            {
                int pos = _presetIndices.IndexOf(_selectedPreset);   // -1 = cleared selection → blank popup
                int newPos = EditorGUILayout.Popup("덱 프리셋", pos, _labels);
                if (newPos != pos && newPos >= 0 && newPos < _presetIndices.Count) _selectedPreset = _presetIndices[newPos];

                _deckName = EditorGUILayout.TextField("이름", _deckName);

                EditorGUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(_selectedPreset < 0))
                {
                    if (GUILayout.Button("내보내기", GUILayout.Width(100))) ExportSelected();
                }
                EditorGUILayout.EndHorizontal();
            }

            if (!string.IsNullOrEmpty(_resultText)) EditorGUILayout.HelpBox(_resultText, _resultType);
        }

        private void ExportSelected()
        {
            int chosen = _selectedPreset;
            Refresh(); // the file on disk is the truth — the game may have saved since the window last looked
            if (_save == null || chosen < 0 || !_presetIndices.Contains(chosen))
            {
                // Never fall back to another preset (Refresh already cleared the selection).
                SetResult("고른 덱 프리셋이 세이브에서 없어졌거나 비었습니다. 다시 고르세요.", MessageType.Error);
                return;
            }

            EnemyDeckExportResult result = EnemyDeckExporter.ExportToProject(_save, chosen, _deckName);
            string lines = string.Join("\n", result.Messages);
            if (result.Success)
            {
                string head = $"적 덱 {result.NewId} 추가 (EnemyDeckTable.json)";
                SetResult(lines.Length > 0 ? head + "\n" + lines : head, MessageType.Info);
            }
            else
            {
                SetResult("내보내기 실패\n" + lines, MessageType.Error);
            }
        }

        private void SetResult(string text, MessageType type)
        {
            _resultText = text;
            _resultType = type;
            Repaint();
        }
    }
}
