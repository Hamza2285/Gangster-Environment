using System;
using System.Collections.Generic;
using UnityEngine;

// The three weapons the player has picked for the weapon circle (the fist is always on it as the fourth). Picked in the
// phone's Inventory app, kept between sessions (PlayerPrefs, by weapon id). PlayerWeaponController builds the circle from it.
//  - The first time (nothing saved) the first three weapons the player owns are picked.
//  - A newly bought weapon goes into an empty spot when there is one.
public static class WeaponLoadout
{
    public const int Size = 3;
    const string Key = "WeaponLoadout";

    /// <summary>Raised when a pick is added or removed.</summary>
    public static event Action Changed;

    static string[] ids;

    // Fresh each play (the editor can keep statics between plays).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        ids = null;
        Changed = null;
    }

    /// <summary>A new game: nothing picked yet.</summary>
    public static void Forget()
    {
        ids = null;
        PlayerPrefs.DeleteKey(Key);
    }

    static string[] Ids
    {
        get
        {
            if (ids != null) return ids;
            ids = new string[Size];
            string saved = PlayerPrefs.GetString(Key, "");
            string[] parts = saved.Split(',');
            for (int i = 0; i < Size && i < parts.Length; i++) ids[i] = parts[i].Trim();
            return ids;
        }
    }

    /// <summary>Has the player's pick been saved yet (false: the first run, the owned weapons get picked).</summary>
    public static bool Saved => PlayerPrefs.HasKey(Key);

    /// <summary>The weapon id in spot <paramref name="index"/> ("" when empty).</summary>
    public static string Get(int index) => index >= 0 && index < Size ? Ids[index] ?? "" : "";

    public static bool Contains(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        for (int i = 0; i < Size; i++) if (Ids[i] == id) return true;
        return false;
    }

    public static int Count
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Size; i++) if (!string.IsNullOrEmpty(Ids[i])) n++;
            return n;
        }
    }

    public static bool IsFull => Count >= Size;

    /// <summary>Picks the weapon into the first empty spot. False when it is already picked or there is no room.</summary>
    public static bool Add(string id)
    {
        if (string.IsNullOrEmpty(id) || Contains(id)) return false;
        for (int i = 0; i < Size; i++)
        {
            if (!string.IsNullOrEmpty(Ids[i])) continue;
            Ids[i] = id;
            Save();
            return true;
        }
        return false;
    }

    /// <summary>Takes the weapon off the circle (its spot becomes empty).</summary>
    public static bool Remove(string id)
    {
        for (int i = 0; i < Size; i++)
        {
            if (Ids[i] != id) continue;
            Ids[i] = "";
            Save();
            return true;
        }
        return false;
    }

    /// <summary>Puts the weapon in spot <paramref name="index"/>, in place of whatever was there.</summary>
    public static void Set(int index, string id)
    {
        if (index < 0 || index >= Size) return;
        if (!string.IsNullOrEmpty(id)) for (int i = 0; i < Size; i++) if (Ids[i] == id) Ids[i] = "";
        Ids[index] = id ?? "";
        Save();
    }

    /// <summary>The first run: picks the first owned weapons into the empty spots and saves.</summary>
    public static void FillIfNew(IEnumerable<string> owned)
    {
        if (Saved) return;
        foreach (string id in owned)
        {
            if (Count >= Size) break;
            if (Contains(id)) continue;
            for (int i = 0; i < Size; i++) if (string.IsNullOrEmpty(Ids[i])) { Ids[i] = id; break; }
        }
        Save();
    }

    /// <summary>Empties the spots of weapons the player no longer has.</summary>
    public static void Prune(Func<string, bool> owns)
    {
        bool changed = false;
        for (int i = 0; i < Size; i++)
        {
            if (string.IsNullOrEmpty(Ids[i]) || owns(Ids[i])) continue;
            Ids[i] = "";
            changed = true;
        }
        if (changed) Save();
    }

    static void Save()
    {
        PlayerPrefs.SetString(Key, string.Join(",", Ids));
        PlayerPrefs.Save();
        Changed?.Invoke();
    }
}

// The inventory's art, from the user's design (Resources/Inventory): the dark round backdrop of the weapon circle, the white
// box of a weapon and the pink glowing box of the selected one, and the fist.
public static class InventoryArt
{
    static Sprite circle, white, pink, fist;
    static bool loaded;

    public static Sprite Circle { get { Load(); return circle; } }
    public static Sprite WhiteBox { get { Load(); return white; } }
    public static Sprite PinkBox { get { Load(); return pink; } }
    public static Sprite Fist { get { Load(); return fist; } }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        circle = Resources.Load<Sprite>("Inventory/Circle");
        white = Resources.Load<Sprite>("Inventory/Box_White");
        pink = Resources.Load<Sprite>("Inventory/Box_Pink");
        fist = Resources.Load<Sprite>("Inventory/Fist");
    }
}
