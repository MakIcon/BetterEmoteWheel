using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BetterEmoteWheel.Settings;
using BetterEmoteWheel.UI;
using HarmonyLib;
using UnityEngine;
using Zorro.Settings;

namespace BetterEmoteWheel.Runtime;

internal enum EmoteWheelLayout
{
    Circle = 0,
    Grid3x3 = 1,
    HorizontalList = 2,
    VerticalList = 3
}

internal static class EmoteWheelRuntime
{
    public const string PlayerPrefsSelectedIndexKey = "BetterEmoteWheel_SelectedIndex";
    private const string PlayerPrefsAppliedIdsKey = "BetterEmoteWheel_AppliedEmoteIds_V2";
    private const string PlayerPrefsRemovedIdsKey = "BetterEmoteWheel_RemovedEmoteIds_V1";

    private const float SettingsRefreshInterval = 1f;
    private const float ShopRefreshInterval = 2f;
    private const float EquippedRefreshInterval = 0.15f;

    // Full shop catalog is used only as an icon/name cache.
    // The wheel itself is built from the player's currently equipped/applied emote.
    private static readonly List<ShopItem> EmoteCatalogItems = new();
    private static readonly List<Texture2D?> EmoteCatalogIcons = new();
    private static readonly List<EmoteWheelEntry> VisibleEmotes = new();
    private static readonly List<Item> AppliedEmoteItems = new();
    private static readonly List<string> AppliedEmotePersistentIds = new();
    private static readonly List<string> RemovedEmotePersistentIds = new();

    private static FieldInfo? _categoryItemDicFieldInfo;
    private static EmoteWheelKeySetting? _keySetting;
    private static EmoteWheelLayoutSetting? _layoutSetting;
    private static EmoteWheelRemoveKeySetting? _removeKeySetting;

    private static float _nextSettingsRefreshTime = -1f;
    private static float _nextShopRefreshTime = -1f;
    private static float _nextEquippedRefreshTime = -1f;
    private static bool _initialized;
    private static bool _loggedMissingShopField;
    private static bool _loggedNoEmoteCategories;
    private static bool _loadedAppliedIds;
    private static int _lastLocalPlayerInstanceId;
    private static string _lastVisibleDebug = string.Empty;

    public static Player? LocalPlayer { get; private set; }

    private sealed class EmoteWheelEntry
    {
        public Item? Item;
        public Texture2D? Icon;
        public string DisplayName = "EMOTE";
    }

    public static void Initialize()
    {
        if (!_initialized)
        {
            _initialized = true;
            _categoryItemDicFieldInfo = AccessTools.Field(typeof(ShopHandler), "m_CategoryItemDic");
        }

        EnsureUiBehaviour();
    }

    private static void EnsureUiBehaviour()
    {
        var existing = UnityEngine.Object.FindObjectOfType<EmoteWheelBehaviour>();
        if (existing != null)
        {
            return;
        }

        var go = new GameObject("BetterEmoteWheel_UI");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<EmoteWheelBehaviour>();
        Debug.Log("[BetterEmoteWheel] UI behaviour created.");
    }

    public static void Tick()
    {
        Initialize();
        RefreshSettingsCache();
        TryRefreshShopFromScene();
        RefreshVisibleEmotes();
    }

    public static void Tick(Player localPlayer)
    {
        if (localPlayer != null)
        {
            try
            {
                var instanceId = localPlayer.GetInstanceID();
                if (instanceId != _lastLocalPlayerInstanceId)
                {
                    _lastLocalPlayerInstanceId = instanceId;
                    ClearWorldEmotes("new local player/world");
                }
            }
            catch
            {
            }

            LocalPlayer = localPlayer;
        }

        Tick();
    }

    private static void ClearWorldEmotes(string reason)
    {
        try
        {
            AppliedEmoteItems.Clear();
            AppliedEmotePersistentIds.Clear();
            RemovedEmotePersistentIds.Clear();
            VisibleEmotes.Clear();

            PlayerPrefs.DeleteKey(PlayerPrefsAppliedIdsKey);
            PlayerPrefs.DeleteKey(PlayerPrefsRemovedIdsKey);
            PlayerPrefs.Save();

            _loadedAppliedIds = true;
            _lastVisibleDebug = string.Empty;
            Debug.Log($"[BetterEmoteWheel] Cleared wheel emotes on world entry: {reason}");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[BetterEmoteWheel] Failed to clear wheel emotes on world entry: {ex.Message}");
        }
    }

    public static Player? GetLocalPlayer()
    {
        if (LocalPlayer != null)
        {
            return LocalPlayer;
        }

        try
        {
            return Player.localPlayer;
        }
        catch
        {
            return null;
        }
    }

    public static KeyCode OpenKey
    {
        get
        {
            RefreshSettingsCache();
            return _keySetting?.Keycode() ?? KeyCode.C;
        }
    }

    public static KeyCode RemoveKey
    {
        get
        {
            RefreshSettingsCache();
            return _removeKeySetting?.Keycode() ?? KeyCode.LeftAlt;
        }
    }

    public static EmoteWheelLayout Layout
    {
        get
        {
            RefreshSettingsCache();
            var raw = _layoutSetting?.Value ?? (int)EmoteWheelLayout.Grid3x3;
            raw = Mathf.Clamp(raw, 0, 3);
            return (EmoteWheelLayout)raw;
        }
    }

    public static int Count
    {
        get
        {
            RefreshVisibleEmotes();
            return VisibleEmotes.Count;
        }
    }

    public static Texture2D? GetIcon(int index)
    {
        RefreshVisibleEmotes();

        if (index < 0 || index >= VisibleEmotes.Count)
        {
            return null;
        }

        return VisibleEmotes[index].Icon;
    }

    public static string GetDisplayName(int index)
    {
        RefreshVisibleEmotes();

        if (index < 0 || index >= VisibleEmotes.Count)
        {
            return "NO EMOTE";
        }

        return VisibleEmotes[index].DisplayName;
    }

    public static bool PlayEmote(int index)
    {
        RefreshVisibleEmotes(true);

        if (index < 0 || index >= VisibleEmotes.Count)
        {
            return false;
        }

        try
        {
            var player = GetLocalPlayer();
            if (player == null || player.refs == null || player.refs.emotes == null)
            {
                return false;
            }

            var item = VisibleEmotes[index].Item;
            if (item == null || item.emoteInfo == null)
            {
                return false;
            }

            player.refs.emotes.PlayEmote(item);
            PlayerPrefs.SetInt(PlayerPrefsSelectedIndexKey, index);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[BetterEmoteWheel] Failed to play emote: {ex}");
            return false;
        }
    }

    public static void RegisterAppliedEmoteFromUnknown(object? source, string reason)
    {
        if (source == null)
        {
            return;
        }

        try
        {
            LoadAppliedIds();
            RegisterAppliedEmoteFromUnknown(source, reason, 0);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[BetterEmoteWheel] Failed to register applied emote from {reason}: {ex.Message}");
        }
    }

    public static void RegisterCurrentInventoryEmote(string reason)
    {
        try
        {
            var player = GetLocalPlayer();
            if (player == null)
            {
                return;
            }

            if (player.TryGetInventory(out var inventory) && inventory != null)
            {
                RegisterAppliedEmote(inventory.emote, reason, allowLooseBookItem: true);
            }
        }
        catch
        {
        }
    }

    private static void RegisterAppliedEmoteFromUnknown(object source, string reason, int depth)
    {
        if (source == null || depth > 3)
        {
            return;
        }

        if (source is Item item)
        {
            RegisterAppliedEmote(item, reason, allowLooseBookItem: true);
            return;
        }

        if (source is ShopItem shopItem)
        {
            RegisterAppliedEmote(shopItem.Item, reason, allowLooseBookItem: true);
            return;
        }

        if (source is Player player)
        {
            RegisterAppliedEmoteFromPlayer(player, reason);
            return;
        }

        if (source is PlayerInventory inventory)
        {
            RegisterAppliedEmote(inventory.emote, reason, allowLooseBookItem: true);
            return;
        }

        var type = source.GetType();

        // PlayerEmotes contains internal animation fields. Do not scan all fields there;
        // only take the local player's inventory emote after the book-equip effect ran.
        if (type.Name == "PlayerEmotes")
        {
            var playerField = AccessTools.Field(type, "player");
            if (playerField != null && playerField.GetValue(source) is Player owner)
            {
                RegisterAppliedEmoteFromPlayer(owner, reason);
            }

            return;
        }

        if (source is IEnumerable enumerable && source is not string)
        {
            var scanned = 0;
            foreach (var value in enumerable)
            {
                if (value != null)
                {
                    RegisterAppliedEmoteFromUnknown(value, reason, depth + 1);
                }

                scanned++;
                if (scanned > 32)
                {
                    break;
                }
            }

            return;
        }

        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (var field in type.GetFields(flags))
        {
            if (field.IsStatic || !LooksLikeEmoteArgumentField(field.Name, field.FieldType))
            {
                continue;
            }

            try
            {
                var value = field.GetValue(source);
                if (value != null)
                {
                    RegisterAppliedEmoteFromUnknown(value, reason, depth + 1);
                }
            }
            catch
            {
            }
        }
    }

    private static void RegisterAppliedEmoteFromPlayer(Player player, string reason)
    {
        if (player == null || !player.IsLocal)
        {
            return;
        }

        LocalPlayer = player;
        if (player.TryGetInventory(out var inventory) && inventory != null)
        {
            RegisterAppliedEmote(inventory.emote, reason, allowLooseBookItem: true);
        }
    }

    private static bool LooksLikeEmoteArgumentField(string name, Type type)
    {
        if (type == typeof(Item) || type == typeof(ShopItem) || type == typeof(PlayerInventory) || type == typeof(Player))
        {
            return true;
        }

        var lower = name.ToLowerInvariant();
        var lowerType = type.Name.ToLowerInvariant();
        return lower.Contains("emote") || lower.Contains("item") || lowerType.Contains("item") || lowerType.Contains("emote");
    }

    private static void RegisterAppliedEmote(Item? item, string reason, bool allowLooseBookItem)
    {
        if (!IsRegisterableAppliedEmote(item, allowLooseBookItem))
        {
            return;
        }

        var emoteItem = item!;
        LoadAppliedIds();
        var emoteId = GetPersistentIdString(emoteItem);
        var fromBookEquip = !string.IsNullOrEmpty(reason) && reason.IndexOf("bookEquip", StringComparison.OrdinalIgnoreCase) >= 0;
        if (!string.IsNullOrEmpty(emoteId) && RemovedEmotePersistentIds.Contains(emoteId))
        {
            if (!fromBookEquip)
            {
                return;
            }

            RemovedEmotePersistentIds.Remove(emoteId);
            SaveRemovedIds();
        }

        for (var i = 0; i < AppliedEmoteItems.Count; i++)
        {
            if (AppliedEmoteItems[i] == emoteItem || SamePersistentItem(AppliedEmoteItems[i], emoteItem))
            {
                return;
            }
        }

        AppliedEmoteItems.Add(emoteItem);
        RememberPersistentId(emoteItem);
        Debug.Log($"[BetterEmoteWheel] Registered applied emote from {reason}: {ResolveDisplayName(emoteItem)}");
    }

    private static bool IsRegisterableAppliedEmote(Item? item, bool allowLooseBookItem)
    {
        if (item == null || item.emoteInfo == null || LooksLikeInternalPlayerAnimation(item))
        {
            return false;
        }

        if (IsSelectableEmoteItem(item))
        {
            return true;
        }

        // When this comes directly from the vanilla book-equip effect or inventory.emote,
        // accept workshop emotes even if their Category/itemObject metadata is incomplete.
        return allowLooseBookItem;
    }

    private static void RememberPersistentId(Item item)
    {
        try
        {
            LoadAppliedIds();
            var id = GetPersistentIdString(item);
            if (string.IsNullOrEmpty(id))
            {
                return;
            }

            if (!AppliedEmotePersistentIds.Contains(id))
            {
                AppliedEmotePersistentIds.Add(id);
                SaveAppliedIds();
            }
        }
        catch
        {
        }
    }

    private static void LoadAppliedIds()
    {
        if (_loadedAppliedIds)
        {
            return;
        }

        _loadedAppliedIds = true;
        AppliedEmotePersistentIds.Clear();
        RemovedEmotePersistentIds.Clear();

        try
        {
            var raw = PlayerPrefs.GetString(PlayerPrefsAppliedIdsKey, string.Empty);
            if (!string.IsNullOrEmpty(raw))
            {
                var parts = raw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in parts)
                {
                    if (!string.IsNullOrEmpty(part) && !AppliedEmotePersistentIds.Contains(part))
                    {
                        AppliedEmotePersistentIds.Add(part);
                    }
                }
            }

            var removedRaw = PlayerPrefs.GetString(PlayerPrefsRemovedIdsKey, string.Empty);
            if (!string.IsNullOrEmpty(removedRaw))
            {
                var removedParts = removedRaw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in removedParts)
                {
                    if (!string.IsNullOrEmpty(part) && !RemovedEmotePersistentIds.Contains(part))
                    {
                        RemovedEmotePersistentIds.Add(part);
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static void SaveRemovedIds()
    {
        try
        {
            PlayerPrefs.SetString(PlayerPrefsRemovedIdsKey, string.Join("|", RemovedEmotePersistentIds.ToArray()));
            PlayerPrefs.Save();
        }
        catch
        {
        }
    }

    private static void SaveAppliedIds()
    {
        try
        {
            PlayerPrefs.SetString(PlayerPrefsAppliedIdsKey, string.Join("|", AppliedEmotePersistentIds.ToArray()));
            PlayerPrefs.Save();
        }
        catch
        {
        }
    }

    private static string? GetPersistentIdString(Item? item)
    {
        if (item == null)
        {
            return null;
        }

        try
        {
            object? idObject = item.persistentID;
            var id = idObject?.ToString();
            if (!string.IsNullOrEmpty(id))
            {
                return id;
            }
        }
        catch
        {
        }

        try
        {
            if (!string.IsNullOrEmpty(item.name))
            {
                return item.name;
            }
        }
        catch
        {
        }

        return null;
    }

    public static bool RemoveVisibleEmote(int index)
    {
        RefreshVisibleEmotes(true);

        if (index < 0 || index >= VisibleEmotes.Count)
        {
            return false;
        }

        var item = VisibleEmotes[index].Item;
        if (item == null)
        {
            return false;
        }

        try
        {
            LoadAppliedIds();
            var id = GetPersistentIdString(item);
            if (!string.IsNullOrEmpty(id))
            {
                AppliedEmotePersistentIds.Remove(id);
                if (!RemovedEmotePersistentIds.Contains(id))
                {
                    RemovedEmotePersistentIds.Add(id);
                }
            }

            AppliedEmoteItems.RemoveAll(existing => existing == item || SamePersistentItem(existing, item));
            VisibleEmotes.RemoveAt(index);
            SaveAppliedIds();
            SaveRemovedIds();
            _lastVisibleDebug = string.Empty;
            Debug.Log($"[BetterEmoteWheel] Removed emote from wheel: {ResolveDisplayName(item)}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[BetterEmoteWheel] Failed to remove emote from wheel: {ex.Message}");
            return false;
        }
    }

    public static void TryCollectEmotesFromShop(ShopHandler? shopHandler)
    {
        if (shopHandler == null)
        {
            return;
        }

        if (_categoryItemDicFieldInfo == null)
        {
            _categoryItemDicFieldInfo = AccessTools.Field(typeof(ShopHandler), "m_CategoryItemDic");
        }

        if (_categoryItemDicFieldInfo == null)
        {
            if (!_loggedMissingShopField)
            {
                _loggedMissingShopField = true;
                Debug.LogWarning("[BetterEmoteWheel] Could not find ShopHandler.m_CategoryItemDic.");
            }

            return;
        }

        try
        {
            if (_categoryItemDicFieldInfo.GetValue(shopHandler) is not Dictionary<ShopItemCategory, List<ShopItem>> categoryItemDic)
            {
                return;
            }

            var foundAny = false;
            foundAny |= TryAddCategory(categoryItemDic, ShopItemCategory.Emotes);
            foundAny |= TryAddCategory(categoryItemDic, ShopItemCategory.Emotes2);

            if (!foundAny && !_loggedNoEmoteCategories)
            {
                _loggedNoEmoteCategories = true;
                Debug.LogWarning("[BetterEmoteWheel] Emote shop categories were not found.");
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[BetterEmoteWheel] Failed to collect shop emotes: {ex}");
        }
    }

    private static bool TryAddCategory(Dictionary<ShopItemCategory, List<ShopItem>> categoryItemDic, ShopItemCategory category)
    {
        if (!categoryItemDic.TryGetValue(category, out var list) || list == null)
        {
            return false;
        }

        foreach (var shopItem in list)
        {
            AddCatalogEmoteIfMissing(shopItem);
        }

        return list.Count > 0;
    }

    private static void AddCatalogEmoteIfMissing(ShopItem shopItem)
    {
        try
        {
            if (shopItem.Item == null || shopItem.Item.emoteInfo == null)
            {
                return;
            }

            for (var i = 0; i < EmoteCatalogItems.Count; i++)
            {
                if (EmoteCatalogItems[i].Item == shopItem.Item)
                {
                    return;
                }
            }

            EmoteCatalogItems.Add(shopItem);
            EmoteCatalogIcons.Add(SpriteToTexture2D(shopItem.Item.icon));
        }
        catch
        {
            // Bad item should not break the whole wheel.
        }
    }

    private static void RefreshVisibleEmotes(bool force = false)
    {
        if (!force && Time.realtimeSinceStartup < _nextEquippedRefreshTime)
        {
            return;
        }

        _nextEquippedRefreshTime = Time.realtimeSinceStartup + EquippedRefreshInterval;
        VisibleEmotes.Clear();
        LoadAppliedIds();
        ResolvePersistedAppliedEmotesFromCatalog();

        foreach (var item in GetAppliedEmoteItems())
        {
            AddVisibleEmote(item);
        }

        var debug = VisibleEmotes.Count == 0 ? "none" : string.Join(", ", VisibleEmotes.ConvertAll(e => e.DisplayName).ToArray());
        if (debug != _lastVisibleDebug)
        {
            _lastVisibleDebug = debug;
            Debug.Log($"[BetterEmoteWheel] Visible applied emotes: {VisibleEmotes.Count} ({debug})");
        }
    }

    private static List<Item> GetAppliedEmoteItems()
    {
        var result = new List<Item>();

        try
        {
            var player = GetLocalPlayer();
            if (player == null)
            {
                return result;
            }

            if (player.TryGetInventory(out var inventory) && inventory != null)
            {
                // This is the actual last equipped emote field used by the vanilla player inventory.
                RegisterAppliedEmote(inventory.emote, "inventory.emote", allowLooseBookItem: true);
                TryAddSelectableEmote(result, inventory.emote, "inventory.emote");

                // Some workshop/custom emote books stay in inventory slots after use.
                // Scan inventory containers, but only accept real emote-book items.
                CollectSelectableEmotesFromInventory(inventory, result);
            }

            AddRegisteredAppliedEmotes(result);

            // Do NOT scan player.refs.emotes here. That component contains internal animation
            // fields like choked/child/strangle emotes, which are not player-selected wheel emotes.
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[BetterEmoteWheel] Failed to read applied emotes: {ex.Message}");
        }

        return result;
    }

    private static void AddRegisteredAppliedEmotes(List<Item> result)
    {
        ResolvePersistedAppliedEmotesFromCatalog();

        foreach (var item in AppliedEmoteItems)
        {
            TryAddSelectableEmote(result, item, "registered.applied");
        }
    }

    private static void ResolvePersistedAppliedEmotesFromCatalog()
    {
        LoadAppliedIds();
        if (AppliedEmotePersistentIds.Count == 0 || EmoteCatalogItems.Count == 0)
        {
            return;
        }

        for (var i = 0; i < EmoteCatalogItems.Count; i++)
        {
            var item = EmoteCatalogItems[i].Item;
            var id = GetPersistentIdString(item);
            if (string.IsNullOrEmpty(id) || !AppliedEmotePersistentIds.Contains(id))
            {
                continue;
            }

            RegisterAppliedEmote(item, "saved.applied", allowLooseBookItem: false);
        }
    }

    private static void CollectSelectableEmotesFromInventory(PlayerInventory inventory, List<Item> result)
    {
        try
        {
            var getItems = AccessTools.Method(typeof(PlayerInventory), "GetItems");
            if (getItems != null)
            {
                CollectInventoryObject(getItems.Invoke(inventory, null), result, 0);
            }
        }
        catch
        {
        }

        try
        {
            var slotsField = AccessTools.Field(typeof(PlayerInventory), "slots");
            if (slotsField != null)
            {
                CollectInventoryObject(slotsField.GetValue(inventory), result, 0);
            }
        }
        catch
        {
        }
    }

    private static void CollectInventoryObject(object? source, List<Item> result, int depth)
    {
        if (source == null || depth > 4)
        {
            return;
        }

        if (source is Item item)
        {
            TryAddSelectableEmote(result, item, "inventory.item");
            return;
        }

        if (source is ShopItem shopItem)
        {
            TryAddSelectableEmote(result, shopItem.Item, "inventory.shopItem");
            return;
        }

        if (source is string)
        {
            return;
        }

        if (source is IEnumerable enumerable)
        {
            var scanned = 0;
            foreach (var value in enumerable)
            {
                CollectInventoryObject(value, result, depth + 1);
                scanned++;
                if (scanned > 96)
                {
                    break;
                }
            }

            return;
        }

        var type = source.GetType();
        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        foreach (var field in type.GetFields(flags))
        {
            if (field.IsStatic || !LooksLikeInventoryItemField(field.Name, field.FieldType))
            {
                continue;
            }

            try
            {
                CollectInventoryObject(field.GetValue(source), result, depth + 1);
            }
            catch
            {
            }
        }

        foreach (var property in type.GetProperties(flags))
        {
            if (property.GetIndexParameters().Length != 0 || !property.CanRead)
            {
                continue;
            }

            var getter = property.GetGetMethod(true);
            if (getter == null || getter.IsStatic || !LooksLikeInventoryItemField(property.Name, property.PropertyType))
            {
                continue;
            }

            try
            {
                CollectInventoryObject(property.GetValue(source, null), result, depth + 1);
            }
            catch
            {
            }
        }
    }

    private static bool LooksLikeInventoryItemField(string name, Type type)
    {
        if (type == typeof(Item) || type == typeof(ShopItem))
        {
            return true;
        }

        var lower = name.ToLowerInvariant();
        var lowerType = type.Name.ToLowerInvariant();

        if (typeof(IEnumerable).IsAssignableFrom(type) && type != typeof(string))
        {
            return lower.Contains("slot") || lower.Contains("item") || lower.Contains("inventory");
        }

        return lower.Contains("item") || lower.Contains("slot") || lowerType.Contains("inventoryslot");
    }

    private static void TryAddSelectableEmote(List<Item> result, Item? item, string source)
    {
        if (!IsSelectableEmoteItem(item) || IsRemovedFromWheel(item))
        {
            return;
        }

        for (var i = 0; i < result.Count; i++)
        {
            if (result[i] == item || SamePersistentItem(result[i], item!))
            {
                return;
            }
        }

        result.Add(item!);
    }

    private static bool IsRemovedFromWheel(Item? item)
    {
        try
        {
            LoadAppliedIds();
            var id = GetPersistentIdString(item);
            return !string.IsNullOrEmpty(id) && RemovedEmotePersistentIds.Contains(id);
        }
        catch
        {
            return false;
        }
    }

    private static bool SamePersistentItem(Item a, Item b)
    {
        try
        {
            var aId = GetPersistentIdString(a);
            var bId = GetPersistentIdString(b);

            if (!string.IsNullOrEmpty(aId) && !string.IsNullOrEmpty(bId))
            {
                return aId == bId;
            }
        }
        catch
        {
        }

        return false;
    }

    private static bool IsSelectableEmoteItem(Item? item)
    {
        if (item == null || item.emoteInfo == null)
        {
            return false;
        }

        // Real shop/workshop emote books live in the two vanilla emote categories.
        // This filter removes cameras/tools/items that merely contain an emoteInfo field.
        try
        {
            if (item.Category == ShopItemCategory.Emotes || item.Category == ShopItemCategory.Emotes2)
            {
                return !LooksLikeInternalPlayerAnimation(item);
            }
        }
        catch
        {
        }

        // Extra fallback for workshop items that forget to set Category but still use EmoteItem prefab logic.
        try
        {
            if (item.itemObject != null)
            {
                var emoteItem = item.itemObject.GetComponentInChildren<EmoteItem>(true);
                if (emoteItem != null)
                {
                    return !LooksLikeInternalPlayerAnimation(item);
                }
            }
        }
        catch
        {
        }

        return false;
    }

    private static bool LooksLikeInternalPlayerAnimation(Item item)
    {
        try
        {
            var raw = $"{item.name} {item.displayName} {item.persistentID} {item.emoteInfo?.displayName}".ToLowerInvariant();
            return raw.Contains("choked")
                   || raw.Contains("strangle")
                   || raw.Contains("childsafe")
                   || raw.Contains("child safe")
                   || raw.Contains("childunsafe")
                   || raw.Contains("child unsafe");
        }
        catch
        {
            return false;
        }
    }

    private static void AddVisibleEmote(Item item)
    {
        for (var i = 0; i < VisibleEmotes.Count; i++)
        {
            if (VisibleEmotes[i].Item == item)
            {
                return;
            }
        }

        var entry = new EmoteWheelEntry
        {
            Item = item,
            DisplayName = ResolveDisplayName(item),
            Icon = ResolveIcon(item)
        };

        VisibleEmotes.Add(entry);
    }

    private static string ResolveDisplayName(Item item)
    {
        try
        {
            for (var i = 0; i < EmoteCatalogItems.Count; i++)
            {
                if (EmoteCatalogItems[i].Item == item && !string.IsNullOrEmpty(EmoteCatalogItems[i].DisplayName))
                {
                    return EmoteCatalogItems[i].DisplayName;
                }
            }

            if (item.emoteInfo != null && !string.IsNullOrEmpty(item.emoteInfo.displayName))
            {
                return item.emoteInfo.displayName;
            }

            if (!string.IsNullOrEmpty(item.displayName))
            {
                return item.displayName;
            }

            if (!string.IsNullOrEmpty(item.name))
            {
                return item.name;
            }
        }
        catch
        {
            // Ignore bad localization/name data.
        }

        return "EMOTE";
    }

    private static Texture2D? ResolveIcon(Item item)
    {
        try
        {
            for (var i = 0; i < EmoteCatalogItems.Count; i++)
            {
                if (EmoteCatalogItems[i].Item == item)
                {
                    return EmoteCatalogIcons[i] ?? SpriteToTexture2D(item.icon);
                }
            }

            return SpriteToTexture2D(item.icon);
        }
        catch
        {
            return null;
        }
    }

    private static void RefreshSettingsCache()
    {
        if (Time.realtimeSinceStartup < _nextSettingsRefreshTime && _keySetting != null && _layoutSetting != null && _removeKeySetting != null)
        {
            return;
        }

        _keySetting ??= GetSetting<EmoteWheelKeySetting>();
        _layoutSetting ??= GetSetting<EmoteWheelLayoutSetting>();
        _removeKeySetting ??= GetSetting<EmoteWheelRemoveKeySetting>();

        if (_keySetting == null)
        {
            _keySetting = GetSetting<EmoteWheelKeySetting>();
        }

        if (_layoutSetting == null)
        {
            _layoutSetting = GetSetting<EmoteWheelLayoutSetting>();
        }

        if (_removeKeySetting == null)
        {
            _removeKeySetting = GetSetting<EmoteWheelRemoveKeySetting>();
        }

        _nextSettingsRefreshTime = Time.realtimeSinceStartup + SettingsRefreshInterval;
    }

    private static T? GetSetting<T>() where T : Setting
    {
        try
        {
            return GameHandler.Instance?.SettingsHandler?.GetSetting<T>();
        }
        catch
        {
            return null;
        }
    }

    private static void TryRefreshShopFromScene()
    {
        if (EmoteCatalogItems.Count > 0)
        {
            return;
        }

        if (Time.realtimeSinceStartup < _nextShopRefreshTime)
        {
            return;
        }

        _nextShopRefreshTime = Time.realtimeSinceStartup + ShopRefreshInterval;

        try
        {
            var shopHandler = UnityEngine.Object.FindObjectOfType<ShopHandler>();
            if (shopHandler != null)
            {
                TryCollectEmotesFromShop(shopHandler);
            }
        }
        catch
        {
            // Some scenes do not have a shop handler.
        }
    }

    private static Texture2D? SpriteToTexture2D(Sprite? sprite)
    {
        if (sprite == null)
        {
            return null;
        }

        try
        {
            var rect = sprite.rect;
            var texture = sprite.texture;

            if (texture == null)
            {
                return null;
            }

            if (Mathf.Approximately(rect.width, texture.width) && Mathf.Approximately(rect.height, texture.height))
            {
                return texture;
            }

            var cropped = new Texture2D((int)rect.width, (int)rect.height, TextureFormat.RGBA32, false);
            cropped.filterMode = FilterMode.Bilinear;
            var pixels = texture.GetPixels((int)rect.x, (int)rect.y, (int)rect.width, (int)rect.height);
            cropped.SetPixels(pixels);
            cropped.Apply();
            return cropped;
        }
        catch
        {
            // If a sprite atlas is not readable, fall back to the full texture.
            try
            {
                return sprite.texture;
            }
            catch
            {
                return null;
            }
        }
    }
}
