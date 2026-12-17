using UnityEngine;
using UnityEngine.SceneManagement;

namespace VNEngine
{
    public class SaveSlotController : MonoBehaviour
    {
        public SaveSlot[] slots = new SaveSlot[3];
        public string newGameScene = "Home";

        void Start()
        {
            RefreshUI();
        }

        void RefreshUI()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;

                int slotIndex = i;
                SaveFile save = SaveManager.GetSaveForSlot(i);

                if (save != null)
                    slots[i].ShowSave(save, () => LoadSlot(slotIndex), () => DeleteSlot(slotIndex));
                else
                    slots[i].ShowEmpty(() => StartNewGame(slotIndex));
            }
        }

        void LoadSlot(int slotIndex)
        {
            SaveManager.current_slot = slotIndex;
            SaveFile save = SaveManager.GetSaveForSlot(slotIndex);
            if (save == null)
            {
                Debug.LogError("[SaveSlotController] LoadSlot: GetSaveForSlot returned null for slot " + slotIndex);
                return;
            }
            Debug.Log("[SaveSlotController] Loading slot " + slotIndex + " scene=" + save.current_scene);
            StartCoroutine(save.Load());
        }

        void StartNewGame(int slotIndex)
        {
            SaveManager.current_slot = slotIndex;
            StatsManager.Clear_All_Stats();
            GameAudioSettings.DeleteAllPrefsExceptVolume();
            // Only reached via ShowEmpty (no save currently in this slot), so there's
            // normally nothing here to delete -- this guards against a stale file left
            // over if the slot's SaveFile failed to deserialize/load earlier without
            // being cleaned up. Deletes only this slot, not the other two.
            SaveManager.DeleteSaveForSlot(slotIndex);
            SceneManager.LoadScene(newGameScene);
        }

        void DeleteSlot(int slotIndex)
        {
            SaveFile save = SaveManager.GetSaveForSlot(slotIndex);
            if (save != null)
                SaveManager.DeleteSave(save);
            RefreshUI();
        }
    }
}
