using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SailwindRadio.Physical;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SailwindRadio.Shops
{
    internal sealed class RadioShopService : IDisposable
    {
        private sealed class Slot
        {
            internal int Kind;
            internal int Index;
            internal ShopRestock Clock = new ShopRestock();
            internal GameObject Anchor;
            internal RadioShopStock Stock;
            internal ShipItem StockItem;
        }
        private sealed class Vendor
        {
            internal IslandSceneryScene Scenery;
            internal ShopArea Area;
            internal Slot[] Slots;
            internal RadioShopStand Stand;
            internal GameObject OwnedNpc;
            // The native keeper the merchant was cloned from. Our keeper follows its region and currency.
            internal Shopkeeper Template;
            internal Collider[] MerchantTriggers;
            internal bool DisplayShown;
            internal bool InitialStockAttempted;
            internal float StageReadyAt = -1f;
            internal float NextStockAttempt;
            internal float NextBuildAttempt;
            // Found while the game was just starting, when native stock spawns at any distance.
            internal bool FoundWhileStarting;
            internal readonly HashSet<string> ReportedReasons = new HashSet<string>();
        }
        private static RadioShopService active;
        private readonly RadioWorldService world;
        private readonly Action<string> warn;
        private readonly Harmony harmony = new Harmony("local.sailwind.radio.shops");
        private readonly List<Vendor> vendors = new List<Vendor>();
        private SaveLoadManager session;
        // Stalls come with their island's scenery scene. A scene load reports it at once. The scan when
        // a session begins finds scenery already loaded, and the slow rescan is only a safety net.
        private const float SafetyScanSeconds = 30f;
        private const float BuildRetrySeconds = .5f;
        // Native scenery takes its island's exact position, so a few centimetres only absorbs rounding.
        private const float InPlaceDistance = .03f;
        // Native ShopItemSpawner spawns stock while the camera is under this distance from it.
        private const float NativeStockDistance = 500f;
        private bool sessionScanned;
        private float nextSafetyScan;
        private bool disposed;
        private bool supported;
        internal bool RestockSuppressed { get; set; }

        internal RadioShopService(RadioWorldService world, Action<string> warn)
        {
            if (active != null) throw new InvalidOperationException("Radio shops already active");
            this.world = world;
            this.warn = warn ?? (_ => { });
            active = this;
            SceneManager.sceneLoaded += SceneLoaded;
            try
            {
                var enterBoat = typeof(ShipItem).GetMethod("EnterBoat", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Collider) }, null);
                var price = typeof(Shopkeeper).GetMethod("GetPrice", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(ShipItem) }, null);
                if (enterBoat == null || price == null || enterBoat.ReturnType != typeof(void) || price.ReturnType != typeof(int))
                    throw new MissingMethodException("Native shop purchase methods changed");
                harmony.Patch(enterBoat, prefix: new HarmonyMethod(typeof(RadioShopService), nameof(BeforeEnterBoat)));
                harmony.Patch(price, prefix: new HarmonyMethod(typeof(RadioShopService), nameof(BeforePrice)));
                var areaEnter = typeof(ShopArea).GetMethod("OnTriggerEnter", BindingFlags.Instance | BindingFlags.NonPublic);
                var keeperEnter = typeof(Shopkeeper).GetMethod("OnTriggerEnter", BindingFlags.Instance | BindingFlags.NonPublic);
                if (areaEnter == null || keeperEnter == null) throw new MissingMethodException("Native shop trigger methods changed");
                harmony.Patch(areaEnter, prefix: new HarmonyMethod(typeof(RadioShopService), nameof(BeforeAreaEnter)));
                harmony.Patch(keeperEnter, prefix: new HarmonyMethod(typeof(RadioShopService), nameof(BeforeKeeperEnter)));
                supported = true;
            }
            catch (Exception error)
            {
                harmony.UnpatchSelf();
                this.warn("Radio shop stock unavailable: " + error.Message);
            }
        }

        internal void Tick()
        {
            if (disposed) return;
            if (session != SaveLoadManager.instance || GameState.currentlyLoading)
            {
                Clear();
                session = SaveLoadManager.instance;
            }
            if (GameState.currentlyLoading || !session || !GameState.playing || GameState.loadingScenes > 0) return;
            // Scenery seen while a save loads is cleared with it, so each session looks once for what is already loaded.
            if (!sessionScanned || Time.unscaledTime >= nextSafetyScan) ScanScenery();
            for (int i = vendors.Count - 1; i >= 0; i--)
            {
                var vendor = vendors[i];
                if (!vendor.Scenery) { Clear(vendor); vendors.RemoveAt(i); continue; }
                if (world.ReadyToStageShop && vendor.StageReadyAt < 0f)
                    vendor.StageReadyAt = Time.unscaledTime;
                if (!vendor.Stand || !vendor.Area) Build(vendor);
                // Build the hidden display as soon as the native scenery is in place. Save/economy readiness
                // can follow several seconds later, especially when loading a save while looking at the stall.
                if (vendor.Stand && vendor.Area && (world.ReadyToStageShop || !vendor.DisplayShown))
                    Update(vendor);
            }
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (disposed) return;
            foreach (var root in scene.GetRootGameObjects())
                if (root)
                    foreach (var scenery in root.GetComponentsInChildren<IslandSceneryScene>())
                        ObserveScenery(scenery);
        }

        private void ScanScenery()
        {
            sessionScanned = true;
            nextSafetyScan = Time.unscaledTime + SafetyScanSeconds;
            foreach (var scenery in UnityEngine.Object.FindObjectsOfType<IslandSceneryScene>())
                ObserveScenery(scenery);
        }

        // Every way of finding scenery comes through here. Only the stall islands become vendors, once each.
        private void ObserveScenery(IslandSceneryScene scenery)
        {
            if (!scenery || !RadioStandLayout.TryAnchor(scenery.parentIslandIndex, out _, out _)) return;
            foreach (var known in vendors)
                if (known.Scenery == scenery) return;
            var vendor = new Vendor
            {
                Scenery = scenery,
                Slots = new Slot[RadioShopCatalog.StockRoles.Length],
                FoundWhileStarting = GameState.justStarted
            };
            for (int i = 0; i < vendor.Slots.Length; i++)
                vendor.Slots[i] = new Slot { Kind = RadioShopCatalog.StockKind(scenery.parentIslandIndex, i), Index = i };
            vendors.Add(vendor);
        }

        // The stand is placed once its scenery sits on its island, and each vendor retries on its own, so
        // a placement that misses never waits for a rescan. A merchant template can stream in later.
        private void Build(Vendor vendor)
        {
            if (Time.unscaledTime < vendor.NextBuildAttempt) return;
            vendor.NextBuildAttempt = Time.unscaledTime + BuildRetrySeconds;
            if (vendor.Stand) TryMerchant(vendor);
            else if (InPlace(vendor.Scenery)) TryDisplay(vendor);
        }

        // Native IslandSceneryScene.Update moves its scenery onto its island. Until then the stand's
        // support ray would look in the wrong place.
        private static bool InPlace(IslandSceneryScene scenery)
        {
            var islands = Refs.islands;
            int index = scenery.parentIslandIndex;
            if (islands == null || index < 0 || index >= islands.Length || !islands[index]) return false;
            return (scenery.transform.position - islands[index].position).sqrMagnitude < InPlaceDistance * InPlaceDistance;
        }

        private void Update(Vendor vendor)
        {
            // Some native NPC components initialize after activation. Keep the
            // broad child triggers closed if one is re-enabled later.
            if (vendor.MerchantTriggers != null)
                foreach (var collider in vendor.MerchantTriggers)
                    if (collider && collider.enabled) collider.enabled = false;
            bool merchantReady = world.ReadyToStageShop && ReadyToStock(vendor);
            bool open = vendor.Area.GetShopkeeper().gameObject.activeInHierarchy &&
                (vendor.Area.openAtNight || (Sun.sun && Sun.sun.localTime >= 7 && Sun.sun.localTime <= 18));
            bool saleReady = SaleReady(vendor, open);
            bool attemptedStock = false;
            foreach (var slot in vendor.Slots)
            {
                slot.Clock.Tick(Time.deltaTime);
                if (slot.Clock.Occupied && (!slot.Stock || slot.Stock.Purchased || !slot.StockItem || slot.StockItem.sold))
                {
                    slot.Clock.Removed();
                    slot.Stock = null;
                    slot.StockItem = null;
                    if (slot.Anchor) UnityEngine.Object.Destroy(slot.Anchor);
                    slot.Anchor = null;
                }
                if (slot.Stock)
                {
                    ProtectStock(slot.Stock);
                    bool visible = StockVisible(vendor, slot.Stock, open, saleReady);
                    if (slot.Stock.gameObject.activeSelf != visible) slot.Stock.gameObject.SetActive(visible);
                    continue;
                }
                if (RestockSuppressed || !merchantReady || !slot.Clock.Ready || !SpawnsHere(vendor, SlotPosition(vendor, slot))) continue;
                // Failed stock creation is retried separately from simulation-time restocking.
                if (vendor.InitialStockAttempted && Time.unscaledTime < vendor.NextStockAttempt) continue;
                attemptedStock = true;
                TryStock(vendor, slot);
            }
            if (attemptedStock)
            {
                vendor.InitialStockAttempted = true;
                vendor.NextStockAttempt = Time.unscaledTime + 5f;
            }
            if (!vendor.DisplayShown && (merchantReady ||
                (vendor.StageReadyAt >= 0f && Time.unscaledTime - vendor.StageReadyAt >= 5f)))
            {
                // Every initial slot is attempted in one update so the display appears as one
                // group. A stall whose stock cannot be created still appears after the delay.
                vendor.DisplayShown = true;
                vendor.Stand.SetVisible(true);
                SetNpcVisible(vendor.OwnedNpc, true);
                var saleTrigger = vendor.OwnedNpc ? vendor.OwnedNpc.GetComponent<SphereCollider>() : null;
                if (saleTrigger) saleTrigger.enabled = true;
                saleReady = SaleReady(vendor, open);
            }
            else if (!vendor.DisplayShown || !open) return;
            foreach (var slot in vendor.Slots)
                if (slot.Stock) slot.Stock.gameObject.SetActive(StockVisible(vendor, slot.Stock, open, saleReady));
        }

        private bool SaleReady(Vendor vendor, bool open) => open && vendor.DisplayShown && world.ReadyForShop && PurchaseEnvironmentReady(vendor);

        // Stock shows while its sale is ready, or while an open shown stall still has it in a player's hands or returning.
        private static bool StockVisible(Vendor vendor, RadioShopStock stock, bool open, bool saleReady) =>
            saleReady || (open && vendor.DisplayShown && KeepStockActive(stock));

        private void TryDisplay(Vendor vendor)
        {
            if (!RadioShopPlacement.TryStand(vendor.Scenery, out var position, out var rotation, out string reason))
            { ReportSetupFailure(vendor, reason); return; }
            try
            {
                vendor.Stand = RadioShopStand.Create(vendor.Scenery.transform, position, rotation, vendor.Scenery.parentIslandIndex);
                vendor.Stand.SetVisible(false);
                Physics.SyncTransforms();
                TryMerchant(vendor);
            }
            catch (Exception error)
            {
                Clear(vendor);
                for (int i = 0; i < vendor.Slots.Length; i++) vendor.Slots[i] = new Slot { Kind = RadioShopCatalog.StockKind(vendor.Scenery.parentIslandIndex, i), Index = i };
                ReportSetupFailure(vendor, error.Message);
            }
        }

        private void TryMerchant(Vendor vendor)
        {
            try { CreateMerchant(vendor); }
            catch (Exception error)
            {
                if (vendor.Area) UnityEngine.Object.Destroy(vendor.Area.gameObject);
                if (vendor.OwnedNpc) UnityEngine.Object.Destroy(vendor.OwnedNpc);
                vendor.Area = null;
                vendor.OwnedNpc = null;
                vendor.MerchantTriggers = null;
                // Streaming can load the native keeper template after the scenery. The stall
                // appears without a keeper once the item world has been ready for 10 s.
                if (vendor.Stand && vendor.StageReadyAt >= 0f && Time.unscaledTime - vendor.StageReadyAt >= 10f)
                {
                    vendor.DisplayShown = true;
                    vendor.Stand.SetVisible(true);
                    // A keeper still missing a minute after the world is ready is not just streaming.
                    if (Time.unscaledTime - vendor.StageReadyAt >= 60f)
                        ReportSetupFailure(vendor, "its merchant is unavailable (" + error.Message + ")");
                }
            }
        }

        private static void CreateMerchant(Vendor vendor)
        {
            GameObject areaObject = null;
            GameObject visual = null;
            try
            {
                var template = FindNativeMerchant(vendor.Scenery, vendor.Stand.transform.position);
                if (!template) throw new MissingComponentException("native shopkeeper template is not loaded yet");
                // Cloning gives the Radio merchant the game's NPC mesh, collider and shop
                // behaviour. The source vendor stays in place. Our transform and stock are owned.
                visual = UnityEngine.Object.Instantiate(template.gameObject, vendor.Scenery.transform);
                visual.SetActive(false);
                visual.name = "Radio shopkeeper";
                visual.transform.position = vendor.Stand.transform.TransformPoint(RadioStandLayout.MerchantOffset);
                visual.transform.rotation = vendor.Stand.transform.rotation * Quaternion.Euler(0, 180, 0);
                var keeper = visual.GetComponent<Shopkeeper>();
                if (!keeper) throw new MissingComponentException("native shopkeeper clone lost Shopkeeper");
                // The native keeper's root trigger owns the held-good resale popup.
                // Its much larger Modular NPC child trigger reaches adjacent stalls.
                // Retain a counter-sized root trigger and close the child triggers.
                vendor.MerchantTriggers = ConfigureMerchantTriggers(visual, vendor.Scenery.parentIslandIndex);
                var saleTrigger = visual.GetComponent<SphereCollider>();
                if (saleTrigger) saleTrigger.enabled = vendor.DisplayShown;
                var home = NativeShopContract.KeeperHome;
                if (home == null || home.FieldType != typeof(Transform)) throw new MissingFieldException("Shopkeeper.homePos changed");
                home.SetValue(keeper, visual.transform);
                var regionField = NativeShopContract.KeeperRegion;
                if (regionField == null || regionField.FieldType != typeof(Region)) throw new MissingFieldException("Shopkeeper.parentRegion changed");
                // Start in the template's region, possibly none yet. ReadyToStock follows later changes.
                regionField.SetValue(keeper, regionField.GetValue(template) as Region);
                vendor.Template = template;
                areaObject = new GameObject("Radio merchant area");
                // Keep the trigger inactive until its keeper and stock list are established.
                // Native OnTriggerEnter reads itemsForSale without a null check, so the
                // list and keeper must both exist before any collider can enter.
                areaObject.SetActive(false);
                areaObject.transform.SetParent(vendor.Stand.transform, false);
                areaObject.transform.localPosition = Vector3.zero;
                areaObject.transform.position = vendor.Stand.transform.position;
                var areaBody = areaObject.AddComponent<Rigidbody>();
                areaBody.isKinematic = true;
                areaBody.useGravity = false;
                var areaCollider = areaObject.AddComponent<BoxCollider>();
                areaCollider.isTrigger = true;
                areaCollider.center = new Vector3(0, 1.15f, 0);
                areaCollider.size = new Vector3(2.65f, 2.3f, 1.5f);
                var area = areaObject.AddComponent<ShopArea>();
                var keeperField = NativeShopContract.AreaKeeper;
                if (keeperField == null || keeperField.FieldType != typeof(Shopkeeper)) throw new MissingFieldException("ShopArea.keeper changed");
                keeperField.SetValue(area, keeper);
                keeper.RegisterShop(area);
                area.itemsForSale = new List<ShipItem>();
                vendor.Area = area;
                vendor.OwnedNpc = visual;
                SetNpcVisible(visual, vendor.DisplayShown);
                visual.SetActive(true);
                areaObject.SetActive(true);
            }
            catch
            {
                if (areaObject) UnityEngine.Object.Destroy(areaObject);
                if (visual) UnityEngine.Object.Destroy(visual);
                throw;
            }
        }

        private static void SetNpcVisible(GameObject npc, bool visible)
        {
            if (!npc) return;
            foreach (var renderer in npc.GetComponentsInChildren<Renderer>(true)) renderer.enabled = visible;
        }

        private static Collider[] ConfigureMerchantTriggers(GameObject npc, int islandIndex)
        {
            var disabled = new List<Collider>();
            bool rootSaleTrigger = false;
            float saleRadius = RadioStalls.TryGet(islandIndex, out var stall) ? stall.SaleRadius : RadioStalls.DefaultSaleRadius;
            foreach (var collider in npc.GetComponentsInChildren<Collider>(true))
            {
                if (!collider.isTrigger) continue;
                if (collider.transform == npc.transform && collider is SphereCollider sphere && !rootSaleTrigger)
                {
                    sphere.radius = Mathf.Min(sphere.radius, saleRadius);
                    rootSaleTrigger = true;
                    continue;
                }
                collider.enabled = false;
                disabled.Add(collider);
            }
            if (!rootSaleTrigger)
                throw new MissingComponentException("native shopkeeper root sale trigger contract changed");
            return disabled.ToArray();
        }

        private static Shopkeeper FindNativeMerchant(IslandSceneryScene scenery, Vector3 standPosition)
        {
            Shopkeeper best = null;
            float bestDistance = 30f;
            // Native ShopArea can deactivate its keeper at night or while offscreen.
            // Search this scenery including inactive children, while retaining the
            // direct-child and built-in-name filters below.
            foreach (var keeper in scenery.GetComponentsInChildren<Shopkeeper>(true))
                if (keeper && keeper.transform.parent == scenery.transform &&
                   NativeKeeperName(keeper.name) &&
                   keeper.GetComponent<Renderer>())
                {
                    float distance = Vector3.Distance(standPosition, keeper.transform.position);
                    if (distance < bestDistance) { best = keeper; bestDistance = distance; }
                }
            return best;
        }

        private static bool NativeKeeperName(string name)
        {
            if (string.Equals(name, "shopkeeper", StringComparison.OrdinalIgnoreCase)) return true;
            const string prefix = "shopkeeper (";
            return name != null && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(")", StringComparison.Ordinal) &&
                int.TryParse(name.Substring(prefix.Length, name.Length - prefix.Length - 1), out _);
        }

        private void ReportSetupFailure(Vendor vendor, string reason)
        {
            if (vendor.ReportedReasons.Add(reason)) warn("Radio shop at " + vendor.Scenery.name + " could not be set up: " + reason);
        }

        private static Vector3 SlotPosition(Vendor vendor, Slot slot) =>
            vendor.Stand.transform.TransformPoint(RadioStandLayout.Slot(vendor.Scenery.parentIslandIndex, slot.Index, vendor.Stand.UsesNativeGoldRockCounter));

        // Native ShopItemSpawner: stock spawns while the game has just started, or while the camera is under
        // 500 m from it. Radio's keeper can become ready after the native start window, so a stall found
        // during it keeps that exemption for its first stock.
        private static bool SpawnsHere(Vendor vendor, Vector3 position) =>
            GameState.justStarted || (vendor.FoundWhileStarting && !vendor.InitialStockAttempted) ||
            (Camera.main && Vector3.Distance(Camera.main.transform.position, position) < NativeStockDistance);

        private void TryStock(Vendor vendor, Slot slot)
        {
            if (!ReadyToStock(vendor)) return;
            var position = SlotPosition(vendor, slot);
            var rotation = vendor.Stand.transform.rotation;
            GameObject anchor = null;
            RadioItemController controller = null;
            try
            {
                anchor = new GameObject("Radio shop stock anchor");
                anchor.SetActive(false);
                anchor.transform.SetParent(vendor.Stand.transform, false);
                anchor.transform.position = position;
                anchor.transform.rotation = rotation;
                Vector3 s = anchor.transform.parent.lossyScale;
                anchor.transform.localScale = new Vector3(1 / s.x, 1 / s.y, 1 / s.z);
                var native = anchor.AddComponent<ShopItemSpawner>();
                native.enabled = false;
                native.priceMult = 1;
                var anchorRenderer = anchor.GetComponent<MeshRenderer>();
                if (!anchorRenderer) throw new MissingComponentException("Native shop spawner renderer was not created");
                anchorRenderer.enabled = false;
                anchor.SetActive(true);
                controller = world.CreateShopStock(anchor.transform, position, rotation, slot.Kind);
                if (!controller) { UnityEngine.Object.Destroy(anchor); return; }
                var stock = controller.gameObject.AddComponent<RadioShopStock>();
                stock.Service = this;
                stock.Shop = vendor.Area;
                stock.Controller = controller;
                stock.Anchor = anchor.transform;
                var stockItem = controller.GetComponent<ShipItem>();
                stockItem.AddToShop(vendor.Area);
                controller.SetShopStock(true);
                slot.Anchor = anchor;
                slot.Stock = stock;
                slot.StockItem = stockItem;
                slot.Clock.Spawned();
                stock.gameObject.SetActive(false);
                Physics.SyncTransforms();
            }
            catch (Exception error)
            {
                if (controller) { vendor.Area.itemsForSale.Remove(controller.GetComponent<ShipItem>()); UnityEngine.Object.Destroy(controller.gameObject); }
                if (anchor) UnityEngine.Object.Destroy(anchor);
                ReportSetupFailure(vendor, error.Message);
            }
        }

        private bool ReadyToStock(Vendor vendor)
        {
            if (!supported || !vendor.Area) return false;
            var keeper = vendor.Area.GetShopkeeper();
            if (!keeper) return false;
            var region = KeeperRegion(vendor);
            return region &&
                NativeShopContract.KeeperEconomy?.GetValue(keeper) != null && NativeShopContract.KeeperReady(vendor.Area);
        }

        // Follow the native template keeper's region, including another mod's assignment. Without
        // the template, native trigger entry alone assigns our keeper's region.
        private static Region KeeperRegion(Vendor vendor)
        {
            var keeper = vendor.Area.GetShopkeeper();
            var region = NativeShopContract.KeeperRegion?.GetValue(keeper) as Region;
            if (vendor.Template && NativeShopContract.KeeperRegion?.GetValue(vendor.Template) is Region native && native && native != region)
            {
                NativeShopContract.KeeperRegion.SetValue(keeper, native);
                region = native;
            }
            return region;
        }

        private bool PurchaseEnvironmentReady(Vendor vendor)
        {
            if (!ReadyToStock(vendor) || vendor.Area.itemsForSale == null) return false;
            int currency = (int)KeeperRegion(vendor).portRegion;
            return currency >= 0 && PlayerGold.currency != null && PlayerGold.currency.Length > currency &&
                PlayerReputation.retailDiscounts != null && PlayerReputation.retailDiscounts.Length > currency &&
                CurrencyMarket.instance && UISoundPlayer.instance && BuyItemUI.instance &&
                DayLogs.instance && DayLogs.instance.dayLogs != null && DayLogs.instance.dayLogs.Length > currency &&
                DayLogs.instance.dayLogs[currency] != null && MoneyNotification.instance;
        }

        private static bool BeforeAreaEnter(ShopArea __instance, Collider other)
        {
            if (active == null) return true;
            var otherKeeper = other ? other.GetComponentInParent<Shopkeeper>() : null;
            var item = other ? other.GetComponentInParent<ShipItem>() : null;
            var stock = item ? item.GetComponent<RadioShopStock>() : null;
            bool unsoldRadioStock = stock && stock.Service == active && !(stock.Purchased && item.sold);
            if (!active.Owns(__instance))
                return !(otherKeeper && active.Owns(otherKeeper)) && !unsoldRadioStock;
            if (otherKeeper) return otherKeeper == __instance.GetShopkeeper();
            return !item || (stock && stock.Purchased && item.sold) || (unsoldRadioStock && stock.Shop == __instance);
        }

        private static bool BeforeKeeperEnter(Shopkeeper __instance, Collider other)
        {
            if (active == null) return true;
            var item = other ? other.GetComponentInParent<ShipItem>() : null;
            var stock = item ? item.GetComponent<RadioShopStock>() : null;
            bool unsoldRadioStock = stock && stock.Service == active && !(stock.Purchased && item.sold);
            if (!active.Owns(__instance)) return !unsoldRadioStock;
            if (!item) return true; // Keep native Region entry for local currency.
            if (unsoldRadioStock) return stock.Shop && stock.Shop.GetShopkeeper() == __instance;
            // Native Shopkeeper.OnTriggerEnter offers resale only for held, sold
            // goods. Keep this scoped to our small counter trigger and ready
            // economy so a neighboring merchant remains the active seller.
            foreach (var vendor in active.vendors)
                if (vendor.OwnedNpc && vendor.OwnedNpc.GetComponent<Shopkeeper>() == __instance)
                    return item.sold && item.held && active.world.ReadyForShop && active.ReadyToStock(vendor) &&
                        Camera.main && Vector3.Distance(Camera.main.transform.position, vendor.Stand.transform.position) <= 3.25f;
            return false;
        }

        private bool Owns(ShopArea area)
        {
            foreach (var vendor in vendors) if (vendor.Area == area) return true;
            return false;
        }

        private bool Owns(Shopkeeper keeper)
        {
            foreach (var vendor in vendors) if (vendor.OwnedNpc && vendor.OwnedNpc.GetComponent<Shopkeeper>() == keeper) return true;
            return false;
        }

        private static bool KeepStockActive(RadioShopStock stock)
        {
            // Native return clears held before its coroutine finishes. Its disabled
            // root collider keeps the object active until that return completes.
            var item = stock.GetComponent<ShipItem>();
            var collider = stock.GetComponent<BoxCollider>();
            return item && (item.held || (collider && !collider.enabled));
        }

        private static void ProtectStock(RadioShopStock stock)
        {
            var item = stock.GetComponent<ShipItem>();
            if (!item || item.sold || stock.Purchased || !stock.Anchor) return;
            // Native callers remove stock from the list before Sell. If ownership has not
            // changed, ordinary stock maintenance makes it available again.
            // AddToShop cannot do this because its existing native shop association is retained.
            if (stock.Shop && stock.Shop.itemsForSale != null && !stock.Shop.itemsForSale.Contains(item))
                stock.Shop.itemsForSale.Add(item);
            // Native pricing requires the direct ShopItemSpawner parent, including hover pricing
            // for stock. Preserve world position while repairing that contract.
            if (item.transform.parent != stock.Anchor) item.transform.SetParent(stock.Anchor, true);
            if (item.held && Vector3.Distance(item.transform.position, stock.Anchor.position) > 1.8f) item.ReturnToShopPos();
        }

        private static void BeforePrice(ShipItem item)
        {
            var stock = item ? item.GetComponent<RadioShopStock>() : null;
            if (stock) ProtectStock(stock);
        }

        private static bool BeforeEnterBoat(ShipItem __instance)
        {
            // Unsold display stock remains tied to its merchant instead of adopting a boat parent.
            return __instance.sold || !__instance.GetComponent<RadioShopStock>();
        }

        private static void Clear(Vendor vendor)
        {
            foreach (var slot in vendor.Slots)
            {
                if (slot.Stock && !slot.Stock.GetComponent<ShipItem>().sold)
                {
                    if (vendor.Area) vendor.Area.itemsForSale.Remove(slot.Stock.GetComponent<ShipItem>());
                    UnityEngine.Object.Destroy(slot.Stock.gameObject);
                }
                if (slot.Anchor) UnityEngine.Object.Destroy(slot.Anchor);
            }
            if (vendor.Stand) UnityEngine.Object.Destroy(vendor.Stand.gameObject);
            if (vendor.Area) UnityEngine.Object.Destroy(vendor.Area.gameObject);
            if (vendor.OwnedNpc) UnityEngine.Object.Destroy(vendor.OwnedNpc);
            vendor.Stand = null;
            vendor.Area = null;
            vendor.OwnedNpc = null;
            vendor.MerchantTriggers = null;
            vendor.DisplayShown = false;
            vendor.InitialStockAttempted = false;
            vendor.StageReadyAt = -1f;
            vendor.NextStockAttempt = 0f;
        }
        private void Clear() { foreach (var vendor in vendors) Clear(vendor); vendors.Clear(); sessionScanned = false; }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            SceneManager.sceneLoaded -= SceneLoaded;
            Clear();
            harmony.UnpatchSelf();
            if (active == this) active = null;
        }
    }
}
