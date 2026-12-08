using System;
using System.Collections.Generic;
using OskarMike.Items;
using UnityEngine;

namespace OskarMike.MapGeneration.Editor
{
    // Room layouts for HotelRoomPrefabBuilder (room-local metres, origin = floor centre, +Z = North).
    // Large rooms follow a 3-lane plan: an open centre (low cover only, exposed HighValue loot)
    // and two flanks with full cover (slot rows, steel barriers, shelves, pillars) and Supply loot.
    // Mood follows the reference images: dim/broken ceiling lights, red beacons, tripod work
    // lights, glowing loot crates, debris and cables on the floor (walk-through decor).
    public static partial class HotelRoomPrefabBuilder
    {
        private static readonly Color RedWork = new(1f, 0.28f, 0.18f);
        private static readonly Color WarmWork = new(1f, 0.88f, 0.65f);
        private static readonly Color MonitorGreen = new(0.35f, 1f, 0.55f);
        private static readonly Color NeonPink = new(1f, 0.2f, 0.45f);

        private static readonly string[] RuinDecor =
        {
            "SM_Prop_DebrisPile_01@0.3", "SM_Prop_DebrisPile_02@0.3", "SM_Prop_DebrisPile_03@0.3",
            "SM_Prop_Wire_Ground_01", "SM_Prop_Cable_01", "SM_Prop_Ammo_Bullet_Cases_01",
            "SM_Prop_Ammo_Bullet_Cases_02", "SM_Prop_Ammo_Bullet_Cases_03", "SM_Prop_BloodPool_01", "SM_Prop_BloodPool_03"
        };

        private static readonly Dictionary<string, Func<RoomSpec>> Specs = new()
        {
            ["Room_HotelLobby"] = () => new RoomSpec { Height = 9f, WallPrefab = "SM_Bld_Casino_Wall_04", LightIntensity = 0.7f }
                .WindowRow(RoomSide.South, 1, 16),
            ["Room_CasinoFloor"] = () =>
            {
                var s = new RoomSpec { Height = 9f, WallPrefab = "SM_Bld_Casino_Wall_04", LightIntensity = 0.6f };
                s.CeilingHoles.Add(new Rect(-5f, -5f, 10f, 10f));
                return s;
            },
            ["Room_VipLounge"] = () => new RoomSpec { WallPrefab = "SM_Bld_Casino_Wall_05", LightIntensity = 0.7f },
            ["Room_GuestSuite"] = () =>
            {
                var s = new RoomSpec { WallPrefab = "SM_Bld_Casino_Wall_01", LightIntensity = 0.5f };
                s.Windows.Add((RoomSide.West, 0, 1));
                s.Windows.Add((RoomSide.West, 0, 6));
                return s;
            },
            ["Room_TheCage"] = () => new RoomSpec { WallPrefab = "SM_Bld_Casino_Wall_03", LightIntensity = 0.45f },
            ["Room_CountRoom"] = () => new RoomSpec { WallPrefab = "SM_Bld_Casino_Wall_03", LightIntensity = 0.7f },
            ["Room_SecurityOffice"] = () => new RoomSpec { WallPrefab = "SM_Bld_Casino_Wall_02", LightIntensity = 0.45f },
            ["Room_KitchenStorage"] = () => new RoomSpec { WallPrefab = "SM_Bld_Casino_Wall_03", LightIntensity = 0.75f },
        };

        private static readonly Dictionary<string, Action<RoomBuild>> Layouts = new()
        {
            ["Room_HotelLobby"] = HotelLobby,
            ["Room_TheCage"] = TheCage,
            ["Room_GuestSuite"] = GuestSuite,
            ["Room_SecurityOffice"] = SecurityOffice,
            ["Room_CasinoFloor"] = CasinoFloor,
            ["Room_KitchenStorage"] = KitchenStorage,
            ["Room_CountRoom"] = CountRoom,
            ["Room_VipLounge"] = VipLounge,
        };

        // 40 x 30, 9 m — grand lobby (ref. image 4): gallery with a double stair, reception
        // fortified with sandbags, fallen chandelier, red work lights, windows high on the south wall.
        private static void HotelLobby(RoomBuild r)
        {
            r.Mezzanine(5f); // stairs x ±[5, 7.5], z [0, 7.5]; gallery z [7.5, 15] at 4.5 m

            // Reception (west flank): desk run facing east, key boxes behind, HighValue behind the desk.
            r.Lining("SM_Prop_Wall_Safe_01", RoomSide.West, 5f, 12.5f, 0.3f);
            foreach (float z in new[] { -8.25f, -5.75f, -3.25f })
            {
                GameObject desk = r.Prop("SM_Prop_Front_Desk_01", -13.5f, z, 90f);
                if (z > -4f) r.OnTop("SM_Prop_Reception_Bell_01", desk, 0f, 0.4f);
                if (z < -8f) r.OnTop("SM_Prop_Hotel_Phone_01", desk, 0f, -0.3f);
            }
            r.Prop("SM_Prop_Front_Desk_01_Pillar_01", -13.5f, -10.1f);
            r.Prop("SM_Prop_Front_Desk_01_Pillar_01", -13.5f, -1.95f);
            r.Sandbags(-11.4f, -6.1f, 90f);
            r.GlowCrate(-16.6f, -5.8f, 90f);
            r.LootFloor(-17.8f, -9.6f, LootPointTier.Supply);
            r.Prop("SM_Prop_Crate_Ammo_01", -17.6f, -3.2f, 80f);

            // Centre: fountain with a sandbag nest, exposed HighValue on its north side.
            r.Prop("SM_Prop_Fountain_01", 0f, -6.5f);
            r.Sandbags(-4.3f, -6.5f, 90f);
            r.Sandbags(4.3f, -6.5f, 90f);
            r.GlowCrate(0.4f, -2.6f, 15f);

            // East: fallen chandelier and red sofas (low cover), luggage barricade.
            r.PropEuler("SM_Prop_Chandelier_01", 9.6f, -3.6f, new Vector3(76f, 35f, 0f));
            r.Decor("SM_Prop_DebrisPile_02", 9.2f, -2.6f, 30f, 0.5f);
            r.Prop("SM_Prop_Sofa_01", 12.6f, -6.6f, -90f);
            r.Prop("SM_Prop_Sofa_01", 9.8f, -9.2f, 0f);
            GameObject coffee = r.Prop("SM_Prop_Coffee_Table_01", 10.8f, -6.8f);
            r.Loot(coffee);
            r.Prop("SM_Prop_Luggage_Cart_01", 16.8f, -10.4f, 30f);
            r.Prop("SM_Prop_Luggage_03", 17.6f, -12.6f, -20f);
            r.LootFloor(18.2f, -13.6f, LootPointTier.Supply);

            // South approach: tipped furniture as crouch cover.
            r.TippedTable("SM_Prop_Sofa_01", -6.5f, -12.2f, 0f, 1f);
            r.TippedTable("SM_Prop_Coffee_Table_01", 6.5f, -12.4f, 10f, 1f);

            // Full cover: column rows on both flanks.
            foreach (var p in new[] { new Vector2(-14.5f, -12.8f), new Vector2(-14.5f, 4f), new Vector2(14.5f, -3.5f), new Vector2(14.5f, 4f), new Vector2(14.5f, -12.8f) })
                r.BigPillar(p.x, p.y);
            r.SteelBarrier(17f, 10.6f, 0f);

            // Under the gallery: key boxes and a shelf.
            GameObject shelf = r.Wall("SM_Prop_Vault_Shelf_01", RoomSide.North, -14f);
            r.Loot(shelf);
            r.Wall("SM_Prop_Pot_Plants_02", RoomSide.North, 12f);

            // Gallery (4.5 m): sniper nest behind sandbags, lounge with loot, supply crate.
            float g = 4.5f;
            r.Prop("SM_Prop_Barrier_Base_Row_01", 12f, 8.7f, 0f, 1f, g);
            r.Prop("SM_Prop_Barrier_Base_Row_01", -12f, 8.7f, 0f, 1f, g);
            r.Prop("SM_Prop_Sofa_01", -14f, 13.6f, 180f, 1f, g);
            GameObject galleryTable = r.Prop("SM_Prop_Coffee_Table_01", -14f, 11.6f, 0f, 1f, g);
            r.Loot(galleryTable);
            GameObject galleryCrate = r.Prop("SM_Prop_Crate_Ammo_01", 17.4f, 13.4f, 0f, 1f, g);
            r.Loot(galleryCrate, LootPointTier.Supply);
            r.WorkLight(0f, 13.2f, new Vector3(0f, 0.5f, -4f), RedWork, 3f, g);

            // Mood.
            r.WorkLight(-9f, -12.8f, new Vector3(-12f, 0.6f, -6f), RedWork);
            r.WorkLight(9.6f, 0.8f, new Vector3(0f, 0.6f, -6.5f), RedWork);
            r.WallBeacon(RoomSide.West, 10f);
            r.WallBeacon(RoomSide.East, -8f);
            r.WallBeacon(RoomSide.North, -6f, 7f);
            r.Prop("SM_Prop_Pot_Plants_02", -18.6f, -13.6f);
            r.Decor("SM_Prop_Sign_Danger_01", -11.4f, -4.2f);
            r.SunShaft(new Vector3(-8f, 10f, -18f), new Vector3(-4f, 0f, -6f));
            r.SunShaft(new Vector3(9f, 10f, -18f), new Vector3(6f, 0f, -8f));
            r.ScatterDecor(45, 1, RuinDecor);
        }

        // 40 x 40, 9 m — casino floor (ref. image 5): collapsed centre with a light shaft and the
        // exposed jackpot, slot-machine flank (west), dark steel-barrier corridor (east), gallery
        // with neon signs and a double stair (north), cashier booth (south-west).
        private static void CasinoFloor(RoomBuild r)
        {
            r.Mezzanine(5f); // stairs x ±[5, 7.5], z [5, 12.5]; gallery z [12.5, 20]

            // Centre (open, roof hole x/z ±5): fallen chandelier, debris, HighValue, low cover ring.
            r.PropEuler("SM_Prop_Chandelier_01", -3.4f, -3.2f, new Vector3(78f, 25f, 0f));
            r.Decor("SM_Prop_DebrisPile_02", 2.6f, -3.6f, 0f, 0.6f);
            r.Decor("SM_Prop_DebrisPile_01", -3.4f, 3.4f, 40f, 0.5f);
            r.Decor("SM_Prop_DebrisPile_03", 0.6f, 0.4f, 70f, 0.35f);
            r.GlowCrate(3.4f, 3.6f, 20f);
            r.SunShaft(new Vector3(-2f, 14f, 2f), new Vector3(0.5f, 0f, -0.5f), 4f);
            r.TippedTable("SM_Prop_Poker_Table_01", -8f, 3.6f, 0f);
            r.TippedTable("SM_Prop_Poker_Table_01", 8.5f, -3.6f, 180f);
            r.Sandbags(-6.5f, -7f, 35f);
            r.Sandbags(10.5f, 1.4f, 90f);
            r.FallenSlot(-3.6f, -12f, 20f);
            r.FallenSlot(3.8f, -12.5f, -15f);

            // Tables (south half): roulette with a HighValue case, blackjack with standard loot.
            GameObject roulette = r.Prop("SM_Prop_Roulette_Table_01", 7.5f, -9.5f);
            r.GlowOnTop(roulette, 0.4f, 0f, 30f);
            GameObject blackjack = r.Prop("SM_Prop_Blackjack_Table_01", -8f, -10.5f, 180f);
            r.OnTop("SM_Item_Casino_Chip_Pile_01", blackjack, 0.3f);
            r.Loot(blackjack);
            r.WorkLight(6.5f, -15.8f, new Vector3(7.5f, 1f, -9.5f), WarmWork);

            // Full cover columns.
            r.BigPillar(-9.5f, -4.5f);
            r.BigPillar(-9.5f, 3.8f);
            r.BigPillar(11f, 7f);
            r.BigPillar(10.6f, -9.5f);

            // West flank: wall slot rows + back-to-back islands form a 3 m side corridor.
            r.WallRow("SM_Prop_Slot_Machine_01", RoomSide.West, -14f, -3.5f, 0.95f);
            r.WallRow("SM_Prop_Slot_Machine_02", RoomSide.West, 3.5f, 11f, 0.95f);
            r.SlotBlock(-14.6f, -8.5f, 6, 90f);
            r.SlotBlock(-14.6f, 6.5f, 4, 90f);

            // Cashier booth (south-west corner): glass walls, Supply inside.
            r.GlassWall(new Vector3(-19.85f, 0f, -15.5f), new Vector3(-16.85f, 0f, -15.5f));
            r.GlassWall(new Vector3(-14f, 0f, -19.85f), new Vector3(-14f, 0f, -16.85f));
            GameObject counter = r.Prop("SM_Prop_Table_Metal_01", -18f, -18.6f);
            r.OnTop("SM_Prop_Chip_Case_01", counter);
            r.Loot(counter, LootPointTier.Supply, 1, 0.5f);
            GameObject ammo = r.Prop("SM_Prop_Crate_Ammo_01", -15.6f, -19f, 90f);
            r.Loot(ammo, LootPointTier.Supply);

            // East flank: dark corridor behind steel barriers, HighValue at its dead end.
            r.SteelBarrier(13.5f, -13.5f);
            r.SteelBarrier(13.5f, -5f);
            r.SteelBarrier(13.5f, 6f);
            r.Prop("SM_Prop_Crate_Stack_01", 17.4f, -8f, 90f);
            r.Prop("SM_Prop_Barrel_Plastic_01", 18.6f, 5f);
            GameObject eastCrate = r.Prop("SM_Prop_Crate_Ammo_01", 17.6f, 9.6f, 90f);
            r.Loot(eastCrate, LootPointTier.Supply);
            r.GlowCrate(17.6f, -17.6f, 90f, "SM_Prop_Crate_Plastic_02");

            // South entrance sandbags.
            r.Sandbags(-5.5f, -17f);
            r.Sandbags(5.5f, -17f);

            // Under the gallery.
            r.Wall("SM_Prop_Fortune_Wheel_01", RoomSide.North, -14f);
            r.Wall("SM_Prop_Chip_Dispenser_01", RoomSide.North, 14f);

            // Gallery (4.5 m): VIP poker tables, neon on its front edge.
            float g = 4.5f;
            foreach (float x in new[] { -12f, 12f })
            {
                GameObject table = r.Prop("SM_Prop_Poker_Table_01", x, 16.2f, 0f, 1f, g);
                r.OnTop("SM_Item_Casino_Chip_Pile_02", table, 0.5f);
                r.Loot(table);
            }

            string[] neons = { "SM_Prop_Casino_Neon_01", "SM_Prop_Casino_Neon_02", "SM_Prop_Casino_Neon_03", "SM_Prop_Casino_Neon_05" };
            float[] neonX = { -16f, -11.5f, 11.5f, 16f };
            for (int i = 0; i < neons.Length; i++)
            {
                r.Decor(neons[i], neonX[i], r.MezzanineFront - 0.08f, 180f, 1.4f, 2.6f);
                r.Glow(new Vector3(neonX[i], 3.2f, r.MezzanineFront - 1f), NeonPink, 1f, 5f);
            }

            // Mood.
            r.WorkLight(-11f, 9.5f, new Vector3(0f, 0.5f, 0f), RedWork, 3f);
            r.WallBeacon(RoomSide.East, -10f);
            r.WallBeacon(RoomSide.West, -16f);
            r.WallBeacon(RoomSide.South, -12f);
            r.WallBeacon(RoomSide.South, 12f);
            r.ScatterDecor(60, 5, RuinDecor);
        }

        // 30 x 30 — the vault (ref. image 3): blown vault door, deposit-box walls, jackpot pile under
        // two work lights in the centre, steel-barrier side passages with supply crates.
        private static void TheCage(RoomBuild r)
        {
            r.Lining("SM_Prop_Wall_Safe_01", RoomSide.West, 0f, 12.5f, 0.35f);
            r.Lining("SM_Prop_Wall_Safe_01", RoomSide.West, 17.5f, 30f, 0.35f);
            r.Lining("SM_Prop_Wall_Safe_01", RoomSide.East, 0f, 12.5f, 0.35f);
            r.Lining("SM_Prop_Wall_Safe_01", RoomSide.East, 17.5f, 30f, 0.35f);
            r.Lining("SM_Prop_Wall_Safe_01", RoomSide.North, 0f, 5f, 0.35f);
            r.Lining("SM_Prop_Wall_Safe_01", RoomSide.North, 17.5f, 30f, 0.35f);
            r.Wall("SM_Bld_Vault_Door_01", RoomSide.North, -8.6f, 0f, 1.8f);
            r.Decor("SM_Prop_DebrisPile_01", -8.6f, 12.4f, 0f, 0.4f);

            // Centre: two glowing crates + gold and cash.
            r.GlowCrate(-1.8f, 3.5f, 10f);
            r.GlowCrate(1.9f, 3.1f, -15f, "SM_Prop_Crate_Plastic_02");
            r.Prop("SM_Prop_GoldPile_01", 0.1f, 1.4f, 30f);
            r.Prop("SM_Prop_Money_Pile_01", -0.4f, 5.6f);
            r.Prop("SM_Prop_Money_Case_01", 3.8f, 5.2f, 25f);
            r.WorkLight(-6f, 8.6f, new Vector3(0f, 0.5f, 3.4f), WarmWork, 1.1f);
            r.WorkLight(6f, 8.6f, new Vector3(0f, 0.5f, 3.4f), WarmWork, 1.1f);

            // Low cover in front of the pile, sandbags at the south entrance.
            r.TippedTable("SM_Prop_Table_Metal_01", -4.5f, -4f, 15f, 1f);
            r.TippedTable("SM_Prop_Table_Metal_01", 4.8f, -6f, -10f, 1f);
            r.Sandbags(-4.5f, -12f);
            r.Sandbags(4.5f, -12f);

            // Side passages behind steel barriers.
            r.SteelBarrier(-9.5f, -8f);
            r.SteelBarrier(-9.5f, 8f);
            r.SteelBarrier(9.5f, -8f);
            r.SteelBarrier(9.5f, 8f);
            GameObject crateW = r.Prop("SM_Prop_Crate_Ammo_01", -12.4f, -6f, 90f);
            r.Loot(crateW, LootPointTier.Supply);
            GameObject crateE = r.Prop("SM_Prop_Crate_Ammo_01", 12.4f, 6f, 90f);
            r.Loot(crateE, LootPointTier.Supply);
            r.LootFloor(-13.4f, 8f, LootPointTier.Standard, 2);
            r.LootFloor(13.4f, -8f, LootPointTier.Standard, 2);
            r.Decor("SM_Prop_Pallet_01", -12f, -12.6f, 15f);
            r.Decor("SM_Prop_Pallet_02", 12.2f, 12.4f, -10f);
            r.Prop("SM_Prop_Crate_Stack_02", 12.4f, -12.4f);

            r.WallBeacon(RoomSide.North, 4f);
            r.WallBeacon(RoomSide.West, 9f, 3.6f);
            r.WallBeacon(RoomSide.East, -9f, 3.6f);
            r.ScatterDecor(35, 2, "SM_Prop_Money_Note_01", "SM_Prop_Ammo_Bullet_Cases_01", "SM_Prop_Ammo_Bullet_Cases_02",
                "SM_Prop_DebrisPile_02@0.3", "SM_Prop_Wire_Ground_01", "SM_Prop_Cable_01", "SM_Prop_BloodPool_04");
        }

        // 20 x 20 — wrecked guest suite (ref. image 2): partition wall with a blasted breach into
        // a small bedroom, light through the west windows, supply table under the window.
        private static void GuestSuite(RoomBuild r)
        {
            // Partition at x = 5: breach z [2.5, 5], broken doorway z [-7.5, -5].
            r.InnerWall(new Vector3(5f, 0f, -10f), new Vector3(5f, 0f, 10f), new Vector2(12.5f, 15f), new Vector2(2.5f, 5f));
            r.Decor("SM_Prop_DebrisPile_02", 4f, 3.75f, 20f, 0.45f);
            r.Decor("SM_Prop_DebrisPile_01", 6.2f, 3.6f, 70f, 0.35f);

            // Main room (west of the partition).
            r.Wall("SM_Prop_Bed_Double_01", RoomSide.North, -5f);
            GameObject bedside = r.Wall("SM_Prop_Bedside_Table_01", RoomSide.North, -7.3f);
            r.OnTop("SM_Prop_Lamp_01", bedside);
            r.Loot(bedside);
            r.Decor("SM_Prop_Bed_Mattress_01", -5.6f, -4.8f, 25f);
            r.PropEuler("SM_Prop_Wardrobe_01", -1.8f, -1.2f, new Vector3(-90f, 15f, 0f)); // tipped: crouch cover
            r.Wall("SM_Prop_Couch_Suite_01", RoomSide.South, 1.8f + 1.5f);

            GameObject table = r.Wall("SM_Prop_Table_Suite_01", RoomSide.West, -6.25f, 0.2f);
            r.OnTop("SM_Prop_AmmoBox_01", table, 0f, -0.4f);
            r.OnTop("SM_Gen_Prop_Medkit_01", table, 0f, 0.4f);
            r.Loot(table, LootPointTier.Supply);
            r.Prop("SM_Prop_Luggage_02", -2.6f, 6.6f, 15f);
            r.Prop("SM_Prop_Rubbish_Bin_01", -8.8f, -8.8f);
            r.SunShaft(new Vector3(-12.5f, 3.4f, 6.25f), new Vector3(-6f, 0f, 3.5f));
            r.SunShaft(new Vector3(-12.5f, 3.4f, -6.25f), new Vector3(-6.5f, 0f, -3.5f));

            // Small bedroom (east of the partition).
            r.Wall("SM_Prop_Bed_Double_01", RoomSide.East, 6.2f);
            GameObject bedside2 = r.Wall("SM_Prop_Bedside_Table_01", RoomSide.East, 3.9f);
            r.Loot(bedside2);
            GameObject minibar = r.Wall("SM_Prop_Minibar_01", RoomSide.East, -6.4f);
            r.Loot(minibar, LootPointTier.Supply);
            r.LootFloor(7.4f, -3.4f);

            r.ScatterDecor(18, 3, "SM_Prop_DebrisPile_02@0.25", "SM_Prop_Ammo_Bullet_Cases_01", "SM_Prop_BloodPool_02",
                "SM_Prop_Wire_Ground_01", "SM_Prop_DebrisPile_03@0.25");
        }

        // 20 x 30 — security control room (ref. image 1): monitor wall and console desks (north),
        // server/locker row (west), raised glass observation booth (south-east), striped barricades.
        private static void SecurityOffice(RoomBuild r)
        {
            foreach (float x in new[] { -5.5f, 5.5f })
            {
                r.Wall("SM_Prop_ScreenWall_01", RoomSide.North, x, 0.05f, 1f, 0f, 1.9f);
                r.Glow(new Vector3(x, 2.6f, r.HalfD - 1.5f), MonitorGreen, 1.4f, 7f);
            }
            foreach (float x in new[] { -7.2f, -3.8f, 3.8f, 7.2f })
                r.Wall("SM_Prop_Security_Monitors_01", RoomSide.North, x, 0.5f);

            // Console desks facing the screens; HighValue crate + keycard on them.
            GameObject deskA = r.Prop("SM_Prop_Security_Desk_01", -3.6f, 9.2f, 180f);
            GameObject deskB = r.Prop("SM_Prop_Security_Desk_01", 3.6f, 9.2f, 180f);
            r.GlowOnTop(deskA, 0f, 0f, 15f, "SM_Prop_Crate_Plastic_02");
            r.GlowOnTop(deskB, 0.6f, 0f, 30f, "SM_Prop_Hotel_Key_01", true);
            r.OnTop("SM_Prop_Computer_Keyboard_01", deskB, -0.6f);
            r.Prop("SM_Prop_Manager_Chair_01", -3.6f, 7f, 0f);
            r.Prop("SM_Prop_Manager_Chair_01", 3.6f, 7.2f, 20f);

            // West: equipment/locker row (full cover along the wall).
            r.WallRow("SM_Prop_Lockers_01", RoomSide.West, -12.5f, -3.5f, 1.5f);
            r.WallRow("SM_Prop_Lockers_01", RoomSide.West, 3.5f, 9.5f, 1.5f);

            // Raised observation booth (south-east): 0.8 m platform, glass walls, gun locker.
            const float ph = 0.8f;
            r.Platform(new Rect(4f, -13.5f, 5.87f, 8f), ph);
            r.GlassWall(new Vector3(4f, 0f, -11f), new Vector3(4f, 0f, -5.5f), ph);
            r.GlassWall(new Vector3(4f, 0f, -5.5f), new Vector3(9.87f, 0f, -5.5f), ph);
            GameObject locker = r.Wall("SM_Prop_Gunlocker_01", RoomSide.East, -12.2f, 0f, 1f, 0f, ph);
            r.Loot(locker, LootPointTier.Standard, 2);
            r.Wall("SM_Prop_Security_Monitors_01", RoomSide.East, -8.6f, 0f, 1f, 0f, ph);

            // Floor: striped barricades, tipped table, sandbags at the south door.
            r.Prop("SM_Prop_Safety_Barrier_01", -4f, -3.5f, 20f);
            r.Prop("SM_Prop_Safety_Barrier_01", 2.8f, 2.4f, -10f);
            r.TippedTable("SM_Prop_Table_Metal_01", -3f, -7f, 10f, 1f);
            r.Sandbags(-4.5f, -11.2f);
            GameObject note = r.Prop("SM_Prop_Table_Metal_01", -6.5f, 2.5f, 90f);
            r.OnTop("SM_Prop_Sign_Danger_01", note);
            r.Loot(note);
            GameObject crate = r.Prop("SM_Prop_Crate_Ammo_01", -7.8f, -13.2f);
            r.Loot(crate, LootPointTier.Supply);
            r.Prop("SM_Prop_AmmoBox_02", -6.4f, -13.4f, 20f);

            r.WallBeacon(RoomSide.West, 11f);
            r.WallBeacon(RoomSide.East, 11f);
            r.WallBeacon(RoomSide.South, -6f);
            r.ScatterDecor(22, 4, "SM_Prop_Cable_01", "SM_Prop_Wire_Ground_01", "SM_Prop_Ammo_Bullet_Cases_03",
                "SM_Item_Clipboard_01", "SM_Prop_DebrisPile_02@0.25");
        }

        // 40 x 20 — kitchen / storage: two rack rows split the room into an open centre lane and
        // two shelf-lined side lanes.
        private static void KitchenStorage(RoomBuild r)
        {
            foreach (float z in new[] { 5f, -5f })
            {
                foreach (float x in new[] { -18.2f, -15.1f, -12f, -8.9f, -5.8f, 5.8f, 8.9f, 12f, 15.1f, 18.2f })
                    r.Prop("SM_Prop_Warehouse_Rack_01", x, z, 90f);
            }

            // North lane: appliances on the wall (weave between them).
            r.Wall("SM_Prop_Fridge_01", RoomSide.North, -12f);
            r.Wall("SM_Prop_Fridge_01", RoomSide.North, -10.6f);
            r.Wall("SM_Prop_Vending_Machine_01", RoomSide.North, 12.5f);
            r.LootFloor(-15f, 7.6f);
            GameObject crateN = r.Prop("SM_Prop_Crate_Ammo_01", -18.4f, 8.3f);
            r.Loot(crateN, LootPointTier.Supply);

            // South lane: barrels, boxes.
            r.Prop("SM_Prop_Barrel_Plastic_01", -14f, -8.3f);
            r.Prop("SM_Prop_CardboardBox_Stack_01", 9f, -8.3f);
            r.Prop("SM_Prop_Crate_Wood_02", 15f, -8.4f);
            r.LootFloor(12.2f, -7.4f);
            GameObject crateS = r.Prop("SM_Prop_Crate_Ammo_01", 18.4f, -8.3f);
            r.Loot(crateS, LootPointTier.Supply);

            // Centre lane: work tables, carts, sandbags, exposed HighValue.
            GameObject tableL = r.Prop("SM_Prop_Table_Metal_Preset_01", -9f, 2.6f);
            GameObject tableR = r.Prop("SM_Prop_Table_Metal_Preset_02", 9f, -2.6f);
            r.Loot(tableL);
            r.Loot(tableR);
            r.Prop("SM_Prop_Janitor_Cart_01", -4f, -2.6f, -10f);
            r.Prop("SM_Prop_Server_Trolley_01", 4f, 2.8f, 20f);
            r.Sandbags(-14.6f, -2.2f);
            r.Sandbags(14.6f, 2.2f);
            r.GlowCrate(-2.8f, 2.6f, 10f);
            r.WorkLight(-3.6f, -7.8f, new Vector3(-2.8f, 0.5f, 2.6f), WarmWork);

            r.WallBeacon(RoomSide.North, 16f);
            r.WallBeacon(RoomSide.South, -16f);
            r.ScatterDecor(30, 6, RuinDecor);
        }

        // 30 x 20 — cash counting room: counting desk = HighValue, shelves around, supply in a corner.
        private static void CountRoom(RoomBuild r)
        {
            GameObject desk = r.Prop("SM_Prop_Desk_01", -6f, 3f);
            r.OnTop("SM_Prop_Counting_Machine_01", desk, -1.2f);
            r.OnTop("SM_Prop_Counting_Machine_01", desk, 0f, 0.5f);
            r.OnTop("SM_Prop_Computer_Monitor_01", desk, 0.4f, 0.8f);
            r.GlowOnTop(desk, 1.2f, -0.3f, 20f, "SM_Prop_Money_Case_01");

            GameObject shelfA = r.Wall("SM_Prop_Vault_Shelf_01", RoomSide.South, -8f);
            GameObject shelfB = r.Wall("SM_Prop_Vault_Shelf_02", RoomSide.South, -5.2f);
            GameObject shelfC = r.Wall("SM_Prop_Vault_Shelf_01", RoomSide.East, 5f);
            GameObject shelfD = r.Wall("SM_Prop_Vault_Shelf_02", RoomSide.East, -5f);
            r.Loot(shelfA);
            r.Loot(shelfC);
            r.Loot(shelfD);
            r.OnTop("SM_Prop_Money_Stack_03", shelfB);

            GameObject table = r.Prop("SM_Prop_Table_Metal_01", 7f, -3f);
            r.OnTop("SM_Prop_Chip_Case_01", table);
            r.Loot(table);

            // Cover: tipped table (low), steel barrier (full).
            r.TippedTable("SM_Prop_Table_Metal_01", 2.5f, 4.5f, 0f, 1f);
            r.Prop("SM_Prop_Barrier_Tall_01", -1f, -4f, 90f);

            GameObject crate = r.Prop("SM_Prop_Crate_Ammo_01", 13f, -8.2f);
            r.Loot(crate, LootPointTier.Supply);
            r.Prop("SM_Prop_Money_Case_01", 12f, 7.6f, -20f);

            r.WallBeacon(RoomSide.North, 8f);
            r.ScatterDecor(16, 7, "SM_Prop_Money_Note_01", "SM_Prop_Ammo_Bullet_Cases_02", "SM_Prop_Cable_01", "SM_Prop_BloodPool_03");
        }

        // 30 x 30 — Council VIP lounge: bar counter (west, supply behind it), open centre around
        // the pool table with HighValue, aquariums and couches as cover (east).
        private static void VipLounge(RoomBuild r)
        {
            // West flank: bar counter facing east, stools, supply behind.
            foreach (float z in new[] { -9.5f, -7f, -4.5f })
            {
                GameObject bar = r.Prop("SM_Prop_Front_Desk_01", -11f, z, 90f);
                r.OnTop("SM_Prop_Bar_Bottle_01", bar, 0f, 0.2f);
            }
            foreach (float z in new[] { -9f, -7f, -5f })
                r.Prop("SM_Prop_Bar_Stool_01", -9.4f, z);
            r.LootFloor(-13.4f, -7f, LootPointTier.Supply);
            GameObject barCrate = r.Prop("SM_Prop_Crate_Ammo_01", -13.6f, -10.6f, 90f);
            r.Loot(barCrate, LootPointTier.Supply);

            // Centre: pool table, tipped furniture, exposed HighValue.
            GameObject pool = r.Prop("SM_Prop_Pool_Table_01", 0f, -5.5f);
            r.Loot(pool);
            r.GlowCrate(3.4f, -2f, 25f);
            r.TippedTable("SM_Prop_Coffee_Table_02", -3.6f, -1.2f, 0f, 1f);
            r.TippedTable("SM_Prop_Sofa_01", -4f, -9.6f, 0f, 1f);
            r.Sandbags(4.6f, -9.2f);

            // East flank: aquariums (full cover) and couches.
            r.Prop("SM_Prop_Fishtank_01", 10.4f, -5.5f, 90f);
            r.Prop("SM_Prop_Fishtank_01", 10.4f, 6f, 90f);
            r.Prop("SM_Prop_Couch_Suite_01", 12.8f, -10f, -90f);
            r.Prop("SM_Prop_Sofa_01", 12.8f, 2.8f, -90f);
            r.BigPillar(8.6f, 0f);

            // North: lounge seating with champagne.
            r.Wall("SM_Prop_Sofa_01", RoomSide.North, -6f);
            GameObject coffee = r.Prop("SM_Prop_Coffee_Table_02", -6f, 11.2f);
            r.OnTop("SM_Prop_Champagne_Bucket_01", coffee);
            r.Loot(coffee);
            r.Wall("SM_Prop_Couch_Suite_01", RoomSide.North, 6f);
            r.Prop("SM_Prop_Martini_Glass_Statue_01", 12f, 12f);
            r.Prop("SM_Prop_Pot_Plants_03", -13.4f, 13.4f);
            r.Prop("SM_Prop_Pot_Plants_03", 13.4f, -13.4f);

            r.WorkLight(-6f, 7f, new Vector3(0f, 0.5f, -3f), RedWork);
            r.WallBeacon(RoomSide.South, -8f);
            r.WallBeacon(RoomSide.North, 9f);
            r.ScatterDecor(25, 8, RuinDecor);
        }
    }
}
