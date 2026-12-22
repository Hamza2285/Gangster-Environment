using System.Collections.Generic;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// What Jason's clothing store sells: one garment per mesh group of Assets/FinalCharacter/T-Pose_Facial_Rig.fbx, with every
    /// colour design delivered for it. Meshes were matched to texture folders by their UV layouts; normal maps by file name,
    /// and by the artwork embossed in them where the names do not say (see the notes on each garment).
    /// The first design of the "tops", "bottoms" and "shoes" starters is what Jason wears in a new game.
    /// </summary>
    public static class JasonWardrobeDesigns
    {
        public sealed class Design
        {
            public string id, name, colour, normal;
            public bool starter;
        }

        public sealed class Garment
        {
            public string category, folder, about;
            public string[] meshes;              // take the design
            public string[] skin = new string[0]; // body pieces / trims shown with it
            public int price, colourSize = 1024, normalSize = 512;
            public bool coarse;                  // ASTC 8x8 instead of 6x6
            public float smoothness = 0.15f, metallic;
            public bool twoSided;
            public readonly List<Design> designs = new List<Design>();

            /// <summary>Adds a design; files are relative to the garment's folder (or a full "Assets/" path), no normal = flat.</summary>
            public Garment Add(string id, string name, string colour, string normal = null, bool starter = false)
            {
                designs.Add(new Design { id = id, name = name, colour = colour, normal = normal, starter = starter });
                return this;
            }
        }

        public const string BareTopId = "tops_bare";
        public const string StarterVestId = "tops_vest_white";
        public const string Watch = "HandWatch";

        public static List<Garment> All()
        {
            var all = new List<Garment>();

            // ------------------------------------------------------------------ bottoms (the starter garment first)
            Garment g = New(all, "bottoms", "Pant_Complete", "Straight jeans with a worn-in wash.", 900, "Pant");
            g.skin = new[] { "Feet" }; // closes the ankle above low shoes; fits inside every pair
            // All five delivered trouser normal maps are the "Side Street" design (its lettering is embossed in each), so only
            // the burgundy pair uses one; the folder's sixth, "Wraith Unit Embossed Vest", belongs to the Shirt_3 jacket.
            g.Add("bottoms_jeans_indigo", "Northbound Indigo Jeans", "02 Indigo - Northbound.png", null, true);
            g.Add("bottoms_jeans_charcoal", "Charcoal Denim Jeans", "01 Original - Charcoal Denim.png");
            g.Add("bottoms_jeans_sand", "Sand Utility Twills", "03 Sand - Utility Twill.png");
            g.Add("bottoms_jeans_burgundy", "Side Street Burgundy Jeans", "04 Burgundy - Side Street.png", "Side Street Cargo Jeans Normal Map-1.png");
            g.Add("bottoms_jeans_olive", "Urban Camo Olive Jeans", "05 Olive - Urban Camo.png");
            g.Add("bottoms_jeans_redline", "Redline Racing Jeans", "06 Black - Redline Racing.png");
            g.Add("bottoms_jeans_ice", "Ice Blue Vintage Jeans", "07 Ice Blue - Vintage Denim.png");

            g = New(all, "bottoms", "Pents 1", "Slim chinos with a leather belt.", 750, "HPant");
            g.skin = new[] { "Feet" };
            g.Add("bottoms_chino_rust", "Rust Chinos", "pent 01.jpg", "pent 01 normal map.jpg");
            g.Add("bottoms_chino_charcoal", "Charcoal Chinos", "pent 02.jpg", "pent 02 normal map.jpg");
            g.Add("bottoms_chino_khaki", "Khaki Chinos", "pent 03.jpg", "pent 03 normal map.jpg");
            g.Add("bottoms_chino_silver", "Silver Grey Chinos", "pent 4.jpg", "pent 4 normal map.jpg");
            g.Add("bottoms_chino_moss", "Moss Camo Chinos", "pent 05.jpg", "pent 05 normal map.jpg");
            g.Add("bottoms_chino_storm", "Storm Camo Chinos", "pent 06.jpg", "pent 06 normal map.jpg");

            g = New(all, "bottoms", "Niker_Complete", "Loose knee-length shorts for the Miami heat.", 450, "Niker");
            g.skin = new[] { "BotBody", "Feet" };
            g.Add("bottoms_shorts_tiger", "Tigerstripe Shorts", "Niker_T1_Dark_Tigerstripe.png", "Niker_T1_Dark_Tigerstripe normal map.jpg");
            g.Add("bottoms_shorts_desert", "Desert Woodland Shorts", "Niker_T2_Desert_Woodland.png", "Niker_T2_Desert_Woodland normal map.jpg");
            g.Add("bottoms_shorts_multicam", "Multicam Shorts", "Niker_T3_Multicam.png", "Niker_T3_Multicam normal map.jpg");
            g.Add("bottoms_shorts_urban", "Urban Digital Shorts", "Niker_T4_Urban_Digital.png", "Niker_T4_Urban_Digital normal map.jpg");
            g.Add("bottoms_shorts_woodland", "Green Woodland Shorts", "Niker_T5_Green_Woodland.png", "Niker_T5_Green_Woodland normal map.jpg");
            g.Add("bottoms_shorts_botanical", "Teal Botanical Shorts", "Precision teal botanical UV atlas repair.png", "Precision teal botanical UV atlas repair normal map.jpg");

            // ------------------------------------------------------------------ tops
            // What Jason wears in a new game. HShirt_In_1 is the model's sleeveless undershirt; no texture was delivered for a
            // plain one, so its white is ours (the HShirt_C prints fit its layout but were painted for sleeves).
            g = New(all, "tops", "HShirt_C", "Ribbed cotton vest. Arms out, ink out.", 0, "HShirt_In_1");
            g.skin = new[] { "TopBody_3", Watch };
            g.Add(StarterVestId, "White Vest", "Assets/_Project/Characters/Jason/Textures/T_Jason_Vest_White.png", null, starter: true);

            g = New(all, "tops", "T_Shirt_Complete", "Soft cotton tee with a back print.", 350, "T_Shirt1");
            g.skin = new[] { "TopBody9", Watch };
            g.Add("tops_tee_nightmile", "Night Mile Tee", "T_Shirt_T01_-_Night_Mile_Black.png", "T_Shirt_T01 - Night Mile Black normal map.jpg");
            g.Add("tops_tee_northline", "Northline Ivory Tee", "T_Shirt_T02 - Northline Ivory.png", "T_Shirt_T02 - Northline Ivory normal map.jpg");
            g.Add("tops_tee_coastal", "Coastal Unit Tee", "T_Shirt_T03 - Coastal Unit Green.png", "T_Shirt_T03 - Coastal Unit Green normal map.jpg");
            g.Add("tops_tee_gridway", "Gridway Navy Tee", "T_Shirt_T04 - Gridway Navy.png", "T_Shirt_T04 - Gridway Navy normal map.jpg");
            g.Add("tops_tee_ark", "Ark District Tee", "T_Shirt_T05 - Ark District Sand.png", "T_Shirt_T05 - Ark District Sand normal map.jpg");
            g.Add("tops_tee_harbor", "Harbor Works Tee", "T_Shirt_T06 - Harbor Works Slate.png", "T_Shirt_T06 - Harbor Works Slate normal map.jpg");
            g.Add("tops_tee_eastbound", "Eastbound Mustard Tee", "T_Shirt_T07 - Eastbound Mustard.png", "T_Shirt_T07 - Eastbound Mustard normal map.jpg");

            // Painted for a tee with sleeves: PShirt_In_A is the mesh whose UVs fill the whole atlas (HShirt_In_1 fits the same
            // layout but has no sleeves). No normal maps were delivered.
            g = New(all, "tops", "HShirt_C", "Street jersey with bold front and back prints.", 400, "PShirt_In_A");
            g.skin = new[] { "TopBody_P", Watch };
            g.Add("tops_jersey_track", "Night Run Track Jersey", "Burgundy urban track jersey UV atlas.png");
            g.Add("tops_jersey_offgrid", "Off Grid Jersey", "Dark green tactical shirt UV atlas.png");
            g.Add("tops_jersey_citytide", "City Tide Jersey", "Deep navy cyan wave UV atlas.png");
            g.Add("tops_jersey_rose", "Blue Rose Jersey", "Ivory blue rose shirt UV atlas.png");
            g.Add("tops_jersey_gold", "Gold District Jersey", "Mustard Gold Streetwear Shirt UV Atlas.png");
            g.Add("tops_jersey_afterdark", "Street Code Jersey", "Street Code After Dark Shirt Atlas.png");

            // The delivered normal maps emboss a leaf pattern (1-5) or the tile print (6): only the matching prints use one.
            g = New(all, "tops", "HShirt_A", "Open short-sleeved shirt over bare skin. Pure Miami.", 600, "HShirt");
            g.skin = new[] { "TopBody_1", Watch };
            g.twoSided = true;
            g.Add("tops_open_leaf", "Night Palm Shirt", "Hawaiian_Leaf_BC.png", "Embossed Leaf Pattern Shirt Normal Map-3.png");
            g.Add("tops_open_label", "Vintage Label Shirt", "T_B_Hawaiian_Beige_BC (3).png", "Embossed TRUE RLGN Tile Texture-6.png");
            g.Add("tops_open_houndstooth", "Tobacco Houndstooth Shirt", "Tobacco Taupe Houndstooth Shirt Texture.png");
            g.Add("tops_open_nightreign", "Night Reign Shirt", "Gangster_Shirt_T1 - Night Reign Ivory.png");
            g.Add("tops_open_undercity", "Undercity Shirt", "Gangster_Shirt_T3 - Undercity Black.png");
            g.Add("tops_open_gravecity", "Grave City Shirt", "Gangster_Shirt_T5 - Grave City Burgundy.png");
            g.Add("tops_open_lastblock", "Last Block Shirt", "Gangster_Shirt_T6 - Last Block Tobacco.png");

            g = New(all, "tops", "Prision_Set", "Boxy V-neck work shirt over a white tee.", 300, "Prison_Shirt_out");
            g.skin = new[] { "Prision_Shirt_in_A", "Prision_Shirt_in_B", "TopBody_P", Watch };
            g.Add("tops_scrub_teal", "Teal Work Shirt", "TP Shirt 4.png", "TP Shirt 4 normal map.jpg");
            g.Add("tops_scrub_black", "Black Crest Work Shirt", "TP Shirt 1.png", "TP Shirt 1 normal map.jpg");
            g.Add("tops_scrub_stone", "Stone Work Shirt", "TP Shirt 2.png", "TP Shirt 2 normal map.jpg");
            g.Add("tops_scrub_mint", "Mint Work Shirt", "TP Shirt 3.png", "TP Shirt 3 normal map.jpg");
            g.Add("tops_scrub_badge", "Badge Work Shirt", "TP Shirt 5.png", "TP Shirt 5 normal map.jpg");
            g.Add("tops_scrub_army", "US Army Work Shirt", "TP Shirt 6.png", "TP Shirt 6 normal map.jpg");

            g = New(all, "tops", "Shirt_2_Complete", "Heavy long-sleeved rugby polo.", 700, "Shirt_21");
            g.skin = new[] { "TopBody2" };
            g.Add("tops_rugby_motion", "Motion Supply Polo", "02 shirt T1.png", "02 shirt T1 normal map.jpg");
            g.Add("tops_rugby_rush", "Rush District Polo", "02 shirt T2.png", "02 shirt T2 normal map.jpg");
            g.Add("tops_rugby_orson", "Orson Keele Polo", "02 shirt T3.png", "02 shirt T3 normal map.jpg");
            g.Add("tops_rugby_urban", "Urban Crest Polo", "02 shirt T4.png", "02 shirt T4 normal map.jpg");
            g.Add("tops_rugby_lowkey", "Low Key Club Polo", "02 shirt T5.png", "02 shirt T5 normal map.jpg");
            g.Add("tops_rugby_stripe", "Striped Motion Polo", "02 shirt T6.png", "02 shirt T6 normal map.jpg");

            g = New(all, "tops", "shirt 01", "Long-sleeved button shirt, worn loose.", 800, "Shirt_11");
            g.skin = new[] { "TopBody1" };
            g.Add("tops_button_denim", "Dark Denim Shirt", "01 shirt T1.png", "01 shirt T1(1) normal map.jpg");
            g.Add("tops_button_taupe", "Taupe Work Shirt", "01 shirt T2.png", "01 shirt T2(1) normal map.jpg");
            g.Add("tops_button_black", "Black Button Shirt", "01 shirt T3.png", "01 shirt T3(1) normal map.jpg");
            g.Add("tops_button_olive", "Olive Utility Shirt", "01 shirt T4 .png", "01 shirt T4  normal map.jpg");
            g.Add("tops_button_redplaid", "Grey Plaid Shirt", "01 shirt T5.png", "01 shirt T5(1) normal map.jpg");
            g.Add("tops_button_blackplaid", "Black Plaid Shirt", "01 shirt T6.png", "01 shirt T6(1) normal map.jpg");

            g = New(all, "tops", "Hineck_Complete", "Warm high-necked sweater.", 850, "Hineck1");
            g.skin = new[] { "TopBody8" };
            g.Add("tops_hineck_sunset", "Sunset High Neck", "Hineck_T1_Design.png", "Hineck_T1 Normal map.jpg");
            g.Add("tops_hineck_scout", "Army Scout High Neck", "Hineck_T2_Design.png", "Hineck_T2 Normal map.jpg");
            g.Add("tops_hineck_army", "Army Peak High Neck", "Hineck_T3_Design.png", "Hineck_T3 Normal map.jpg");
            g.Add("tops_hineck_northbound", "Northbound High Neck", "Hineck_T4_Design.png", "Hineck_T4 Normal map.jpg");
            g.Add("tops_hineck_sand", "Sand High Neck", "Hineck_T5_Design.png", "Hineck_T5 Normal map.jpg");
            g.Add("tops_hineck_coastline", "Coastline High Neck", "Hineck_T6_Design.png", "Hineck_T6 Normal map.jpg");

            g = New(all, "tops", "Shirt_4_Complete", "Heavyweight hoodie with a big back print.", 1200, "Shirt_41");
            g.skin = new[] { "TopBody5" };
            g.Add("tops_hoodie_kings", "Street Kings Hoodie", "Street Kings Skull Hoodie Back Print-1.png", "Street Kings Skull Hoodie Back Print-1 normal map.jpg");
            g.Add("tops_hoodie_ghostcrew", "Ghost Crew Hoodie", "Golden Ghost Crew Hoodie Texture-2.png", "Golden Ghost Crew Hoodie Texture-2 normal map.jpg");
            g.Add("tops_hoodie_runners", "Night Runners Hoodie", "Night Runners astronaut skull hoodie back print-3.png", "Night Runners astronaut skull hoodie back print-3 normal map.jpg");
            g.Add("tops_hoodie_afterdark", "After Dark Hoodie", "After Dark Skull Hoodie Print-4.png", "After Dark Skull Hoodie Print-4 normal map.jpg");
            g.Add("tops_hoodie_outlaw", "Outlaw Territory Hoodie", "Hoodie UV atlas with raven skull emblem-5.png", "Hoodie UV atlas with raven skull emblem-5 normal map.jpg");
            g.Add("tops_hoodie_nofear", "No Fear Hoodie", "No Fear Oni Mask Hoodie Print-6.png", "No Fear Oni Mask Hoodie Print-6 normal map.jpg");

            // Normal maps paired by the emblem embossed on the back. None was delivered for Iron Watch (its file would be the
            // second Cold Block one), so that jacket stays flat.
            g = New(all, "tops", "Shirt_3_Complete", "Cropped-sleeve field jacket over a shirt.", 1800, "Shirt_31");
            g.skin = new[] { "TopBody3", "TopBody4", Watch };
            g.smoothness = 0.22f;
            g.Add("tops_field_outlaw", "Outlaw Union Jacket", "Rugged Outlaw Leather Jacket Atlas-1.png", "Outlaw Union Vest Normal Map-6.png");
            g.Add("tops_field_coldblock", "Cold Block Jacket", "Navy denim raven jacket texture atlas-2.png", "Cold Block Vest Normal Map-5.png");
            g.Add("tops_field_ironwatch", "Iron Watch Jacket", "Forest green tactical jacket texture atlas-3.png");
            g.Add("tops_field_dust", "Dust Company Jacket", "Desert scorpion camouflage garment atlas-4.png", "Purple-Blue Camo Vest Normal Map-3.png");
            g.Add("tops_field_wraith", "Wraith Unit Jacket", "Wraith Unit woodland camouflage texture atlas-5.png", "Tactical Vest Normal Map UV Layout-1.png");
            g.Add("tops_field_nightriders", "Night Riders Jacket", "Night Riders leather biker jacket atlas-6.png", "Night Riders Vest Normal Map-2.png");

            g = New(all, "tops", "Shirt_5_Complete", "Open jacket over a printed tee.", 2200, "polySurface93");
            g.skin = new[] { "TopBody6", "TopBody7", Watch };
            g.smoothness = 0.22f;
            g.Add("tops_jacket_moto", "After Dark Moto Jacket", "After Dark Charcoal Moto Jacket Texture-1.png", "After Dark Charcoal Moto Jacket Texture-1 normal map.jpg");
            g.Add("tops_jacket_varsity", "Night Runners Varsity", "Night Runners indigo varsity jacket atlas-2.png", "Night Runners indigo varsity jacket atlas-2 normal map.jpg");
            g.Add("tops_jacket_raven", "Outlaw Utility Jacket", "Desert Plaid Raven Utility Jacket Atlas-3.png", "Desert Plaid Raven Utility Jacket Atlas-3 normal map.jpg");
            g.Add("tops_jacket_kings", "Street Kings Bomber", "Olive Street Kings Bomber Atlas-4.png", "Olive Street Kings Bomber Atlas-4 normal map.jpg");
            g.Add("tops_jacket_shadow", "Shadow Unit Jacket", "Forest Camo Shadow Unit Jacket Atlas-5.png", "Forest Camo Shadow Unit Jacket Atlas-5 normal map.jpg");
            g.Add("tops_jacket_redreign", "Red Reign Jacket", "Burgundy Thorned Rose Jacket Texture-6.png", "Burgundy Thorned Rose Jacket Texture-6 normal map.jpg");

            // ------------------------------------------------------------------ shoes (the starter garment first)
            g = Shoes(all, "Shoes N1", "Cushioned runners with an air sole.", 700, "polySurface24", "polySurface26");
            g.Add("shoes_air_white", "White Air Runners", "Shoes 1.png", "shoe 01 normal map.jpg", true);
            g.Add("shoes_air_grey", "Grey Dash Runners", "Shoes 2.png", "shoe 02 normal map.jpg");
            g.Add("shoes_air_black", "Blackout Runners", "Shoes 3.png", "shoe 03 normal map.jpg");
            g.Add("shoes_air_sky", "Sky Blue Runners", "Shoes 4.png", "shoe 04 normal map.jpg");
            g.Add("shoes_air_volt", "Volt Runners", "Shoes 5.png", "shoe 05 normal map.jpg");
            g.Add("shoes_air_red", "Red Court Runners", "Shoes 6.png", "shoe 06 normal map.jpg");

            g = Shoes(all, "Shoes_N_Complete", "Padded basketball high-tops.", 850, "polySurface8", "polySurface9");
            foreach (string[] s in new[] { new[] { "01_CINDER", "Cinder" }, new[] { "02_STRATA", "Strata" }, new[] { "03_ALBA", "Alba" }, new[] { "04_TIDAL", "Tidal" }, new[] { "05_GROVE", "Grove" }, new[] { "06_ORBIT", "Orbit" } })
                g.Add("shoes_hightop_" + s[1].ToLowerInvariant(), s[1] + " High-Tops", $"Shoes_{s[0]}_SeamFixed_2048.png", $"Shoes_{s[0]}_SeamFixed_2048 normal map.jpg");

            Numbered(Shoes(all, "Shoes_N2_Complete", "Tough lace-up leather boots.", 950, "polySurface34", "polySurface36"), "shoes_boot", "Shoes_N2",
                "Brown Leather Boots", "Navy Leather Boots", "Olive Field Boots", "Oxblood Boots", "Black Leather Boots", "Chestnut Boots").smoothness = 0.35f;
            Numbered(Shoes(all, "Shoes_N3_Complete", "Classic canvas high-tops.", 500, "polySurface37", "polySurface44"), "shoes_canvas", "Shoes_N3",
                "White Canvas High-Tops", "Black Canvas High-Tops", "Denim High-Tops", "Burgundy High-Tops", "Slate High-Tops", "Brown Suede High-Tops");
            Numbered(Shoes(all, "Shoes_N4_Complete", "Low skate shoes.", 450, "polySurface63", "polySurface74"), "shoes_skate", "Shoes_N4",
                "Plum Skate Shoes", "Metro Skate Shoes", "Fern Skate Shoes", "Sienna Skate Shoes", "Cobra Skate Shoes", "Blue Skate Shoes");
            Numbered(Shoes(all, "Shoes_N5_Complete", "Chunky-soled trail shoes.", 650, "polySurface88", "polySurface90"), "shoes_trail", "Shoes_N5",
                "Ridge Trail Shoes", "Coast Trail Shoes", "Moss Trail Shoes", "Vino Trail Shoes", "Volt Trail Shoes", "Onyx Trail Shoes", "Mustard Trail Shoes");

            // ------------------------------------------------------------------ caps, glasses, masks
            g = Small(New(all, "caps", "Cap_Complete", "Curved-brim cap with an embroidered front.", 250, "Cap"));
            g.Add("caps_sidestreet", "Side Street Cap", "Emerald cap UV atlas with embroidery.png", "Emerald cap UV atlas with embroidery normal map.jpg");
            g.Add("caps_flame", "Green Flame Cap", "Forest green flame-embroidered cap atlas.png", "Forest green flame-embroidered cap atlas normal map.jpg");
            g.Add("caps_racing", "Graphite Racing Cap", "Graphite Racing Cap UV Retexture.png", "Graphite Racing Cap UV Retexture normal map.jpg");
            g.Add("caps_northbound", "Northbound Cap", "Midnight navy Northbound cap texture.png", "Midnight navy Northbound cap texture normal map.jpg");
            g.Add("caps_freespirit", "Free Spirit Cap", "Sand canvas cap with Free Spirit embroidery.png", "Sand canvas cap with Free Spirit embroidery normal map.jpg");
            g.Add("caps_chevron", "White Chevron Cap", "Snow white chevron cap texture.png", "Snow white chevron cap texture normal map.jpg");
            g.Add("caps_nightshift", "Night Shift Cap", "Washed black cap with Night Shift embroidery.png", "Washed black cap with Night Shift embroidery normal map.jpg");

            g = Small(New(all, "glasses", "Glasses_Complete", "Thick square frames with tinted lenses.", 520, "polySurface57", "polySurface58", "polySurface69"));
            g.smoothness = 0.75f;
            g.metallic = 0.2f;
            foreach (string[] s in new[] { new[] { "gold", "Royal Gold Squares", "01 Royal Gold - Smoke" }, new[] { "onyx", "Onyx Squares", "02 Onyx Gold - Noir" },
                         new[] { "champagne", "Champagne Squares", "03 Champagne - Ice" }, new[] { "tortoise", "Tortoise Squares", "04 Tortoise - Amber" },
                         new[] { "burgundy", "Burgundy Squares", "05 Burgundy Rose Gold" }, new[] { "pearl", "Pearl Squares", "06 Pearl Gold - Emerald" } })
                g.Add("glasses_square_" + s[0], s[1], s[2] + ".png", s[2] + " normal map.jpg");

            // Paired by the number at the end of the names (all share one layout); the crimson pair has no number, so it takes 6.
            g = Small(New(all, "glasses", "Glasses_1_Complete", "Round frames with mirrored lenses.", 480, "polySurface100", "polySurface106", "polySurface114"));
            g.smoothness = 0.75f;
            g.metallic = 0.2f;
            g.Add("glasses_round_rosegold", "Rose Gold Rounds", "Ivory rose-gold eyewear texture atlas-1.png", "Neon Eyewear Texture Normal Map-1.png");
            g.Add("glasses_round_silver", "Silver Blue Rounds", "Silver-blue luxury eyewear texture atlas-2 1.png", "Purple-Blue Embossed Glasses Normal Map-2.png");
            g.Add("glasses_round_champagne", "Champagne Rounds", "Champagne-gold luxury eyewear atlas-3.png", "Pearl Rose Gold Glasses Normal Map-3.png");
            g.Add("glasses_round_emerald", "Emerald Rounds", "Emerald luxury eyewear texture atlas-4.png", "Tangent-Space Glasses Normal Map-4.png");
            g.Add("glasses_round_tortoise", "Tortoise Rounds", "Luxury tortoiseshell eyewear texture atlas-5.png", "Detailed Glasses Texture Normal Map-5.png");
            g.Add("glasses_round_crimson", "Crimson Rounds", "Carbon-black eyewear UV atlas with crimson lenses.png", "Vivid Purple-Blue Glasses Normal Map-6.png");

            g = Small(New(all, "masks", "Mask_Complete", "Bandana tied over the nose and mouth.", 200, "Mask"));
            string[] masks = { "Skull Jaw Bandana", "Woodland Bandana", "Toxic Paisley Bandana", "Plain Black Bandana", "Night Run Bandana", "Red Paisley Bandana", "Aztec Bandana" };
            for (int i = 1; i <= masks.Length; i++)
                g.Add("masks_" + i, masks[i - 1], $"mask {i}.png", $"mask {i} normal map.jpg");
            return all;
        }

        private static Garment New(List<Garment> all, string category, string folder, string about, int price, params string[] meshes)
        {
            var g = new Garment { category = category, folder = folder, about = about, price = price, meshes = meshes };
            all.Add(g);
            return g;
        }

        private static Garment Shoes(List<Garment> all, string folder, string about, int price, params string[] meshes)
        {
            Garment g = New(all, "shoes", folder, about, price, meshes);
            g.coarse = true;
            g.smoothness = 0.25f;
            return g;
        }

        private static Garment Small(Garment g)
        {
            g.colourSize = 512;
            g.normalSize = 512;
            g.twoSided = true;
            return g;
        }

        private static Garment Numbered(Garment g, string id, string file, params string[] names)
        {
            for (int i = 1; i <= names.Length; i++) g.Add($"{id}_{i}", names[i - 1], $"{file}_T{i}.png", $"{file}_T{i} normal map.jpg");
            return g;
        }
    }
}
