using System;
using R3;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using System.Threading;
using System.Threading.Tasks;

namespace CharacterCreation
{
    /// <summary>
    /// Scene navigation for the top-level game mode menu.
    /// Button events are subscribed through R3 in code.
    /// </summary>
    public sealed class GameModeMenu : MonoBehaviour
    {
        [Header("Buttons")]
        [SerializeField] private Button characterEditorButton;
        [SerializeField] private Button onlineButton;
        [SerializeField] private Button exitButton;
        [SerializeField] private Button synchronizeCharactersButton;
        [SerializeField] private TMP_Text synchronizationStatus;
        [SerializeField] private GameObject synchronizationPanel;
        [SerializeField] private TMP_Text synchronizationProgress;

        [Header("Scenes")]
        [SerializeField] private string characterEditorSceneName = "GameScene";
        [SerializeField] private string onlineSceneName = "OnlineScene";

        private readonly CompositeDisposable _subscriptions = new();
        private readonly CancellationTokenSource _syncCancellation = new();
        private bool _syncInProgress;

        private void Awake()
        {
            if (synchronizationPanel != null) synchronizationPanel.SetActive(false);
            SubscribeButton(characterEditorButton, OpenCharacterEditor, nameof(characterEditorButton));
            SubscribeButton(onlineButton, OpenOnline, nameof(onlineButton));
            SubscribeButton(exitButton, ExitApplication, nameof(exitButton));
            if (synchronizeCharactersButton != null)
                _subscriptions.Add(synchronizeCharactersButton.OnClickAsObservable().Subscribe(unit => { _ = SynchronizeCharacters(); }));
        }

        private void OnDestroy()
        {
            _subscriptions.Dispose();
            _syncCancellation.Cancel();
            _syncCancellation.Dispose();
        }

        private async Task SynchronizeCharacters()
        {
            if (_syncInProgress) return;
            _syncInProgress = true;
            if (synchronizeCharactersButton != null) synchronizeCharactersButton.interactable = false;
            if (synchronizationProgress != null) synchronizationProgress.text = "Подождите…";
            if (synchronizationPanel != null) synchronizationPanel.SetActive(true);
            SetSyncStatus("Синхронизация персонажей…");
            try
            {
                using var service = new CharacterCloudSyncService(_syncCancellation.Token);
                using var progress = service.Progress.Subscribe(ShowSyncProgress);
                SetSyncStatus(await service.Synchronize());
            }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException exception) { SetSyncStatus(exception.Message); }
            catch (Exception exception) when (exception is System.IO.IOException || exception is UnauthorizedAccessException)
            { SetSyncStatus("Не удалось прочитать или записать локальные файлы персонажей."); }
            catch (Exception) { SetSyncStatus("Не удалось завершить синхронизацию персонажей."); }
            finally
            {
                _syncInProgress = false;
                if (this != null && synchronizeCharactersButton != null) synchronizeCharactersButton.interactable = true;
                if (this != null && synchronizationPanel != null) synchronizationPanel.SetActive(false);
            }
        }

        private void ShowSyncProgress(string message)
        {
            if (this != null && synchronizationProgress != null)
                synchronizationProgress.text = $"Подождите…\n{message}";
        }

        private void SetSyncStatus(string message)
        {
            if (this == null) return;
            if (synchronizationStatus != null) synchronizationStatus.text = message;
            else Debug.Log($"[CharacterCloudSync] {message}", this);
        }

        private void OpenCharacterEditor()
        {
            LoadScene(characterEditorSceneName);
        }

        private void OpenOnline()
        {
            LoadScene(onlineSceneName);
        }

        private void ExitApplication()
        {
            Debug.Log("[GameModeMenu.ExitApplication] Exit requested.");

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void SubscribeButton(Button button, Action onClick, string buttonName)
        {
            if (button == null)
            {
                Debug.LogError($"[GameModeMenu.SubscribeButton] Button '{buttonName}' is not assigned.", this);
                return;
            }

            _subscriptions.Add(button.OnClickAsObservable().Subscribe(_ => onClick()));
        }

        private static void LoadScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                Debug.LogError("[GameModeMenu.LoadScene] Scene name is empty.");
                return;
            }

            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"[GameModeMenu.LoadScene] Scene '{sceneName}' is not included in Build Settings.");
                return;
            }

            Debug.Log($"[GameModeMenu.LoadScene] Loading scene '{sceneName}'.");
            SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        }
    }
}
