using UnityEditor;

// Testing: open or shut the story-locked shops (clothing stores, car showroom, garages) without playing the story.
static class ShopStoryLockMenu
{
    [MenuItem("Tools/OpenworldCrime/Story/Unlock All Shops")]
    static void UnlockAll()
    {
        foreach (ShopStoryLock.Kind kind in System.Enum.GetValues(typeof(ShopStoryLock.Kind))) ShopStoryLock.Unlock(kind);
    }

    [MenuItem("Tools/OpenworldCrime/Story/Lock Story Shops")]
    static void LockAll() => ShopStoryLock.LockAll();
}
