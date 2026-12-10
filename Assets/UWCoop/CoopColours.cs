using System;
using System.Collections.Generic;
using UnityEngine;
using UnderworldRevisited.Build;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE FIGURE'S COLORS (per user 2026-12-10: "put the color buttons in looks behind a menu opened with a "Colors" button, and
    // inside the colors menu there are a wider range of editable colors + hue/sat/brightness sliders instead of flat color
    // choices? For example ... Looks > Colors > Skintones > HSB sliders to adjust the skintones"). Every figure a player can be
    // has its parts tagged on the palette's shade ramps (Rules, each checked picture by picture 2026-12-10): skin, hair,
    // armor, top, sleeves, legs, boots, trim. Where one ramp draws two things (a woman's hair and trousers), the height above
    // the feet tells them apart. A part keeps its drawn shading: the hue is set, saturation and brightness are scaled. The
    // second game draws much of its hair in the palette's black (slot 1), which its hair rules take only about the head;
    // black given a hue or more brightness is lifted, or no setting would show on it. The Remastered view shows the color
    // as set; the original view takes the nearest of its palette's.
    public struct CoopPartColour
    {
        public const byte Drawn = 20; // saturation and brightness as drawn: 0..40, every 5 percent

        public byte Hue;              // 0 as drawn, 1..72 every 5 degrees
        public byte Saturation;
        public byte Brightness;

        public static readonly CoopPartColour AsDrawn = new CoopPartColour { Saturation = Drawn, Brightness = Drawn };

        public bool IsDrawn => Hue == 0 && Saturation == Drawn && Brightness == Drawn;

        public bool Same(CoopPartColour pOOther)
        {
            return Hue == pOOther.Hue && Saturation == pOOther.Saturation && Brightness == pOOther.Brightness;
        }
    }

    public static class CoopColours
    {
        public const int Parts = 8;
        public const int Skin = 0, Hair = 1, Armour = 2, Top = 3, Sleeves = 4, Legs = 5, Boots = 6, Trim = 7;
        public const int HueSteps = 72;
        public const int LevelSteps = 40;

        private static readonly string[] PartNames = { "Skin", "Hair", "Armor", "Top", "Sleeves", "Legs", "Boots", "Trim" };

        // A figure's key: the creature's id, Second set for the second game's art.
        private const int Second = 0x100;

        private const int FrontView = 4;

        private sealed class Rule
        {
            public int Part;
            public float Above, UpTo, Aside; // height above the feet and distance from the middle, in figure heights
            public byte[] Slots;             // from, to pairs
        }

        private static Rule R(int piPart, float pfAbove, float pfUpTo, float pfAside, params byte[] pySlots)
        {
            return new Rule { Part = piPart, Above = pfAbove, UpTo = pfUpTo, Aside = pfAside, Slots = pySlots };
        }

        // The first rule that matches a pixel names its part.
        private static readonly Dictionary<int, Rule[]> Rules = new Dictionary<int, Rule[]>
        {
            { 0x46, new[] { R(Skin, -9, 9, 9, 0x50, 0x5F), R(Armour, -9, 9, 9, 0x90, 0x9F), R(Trim, -9, 9, 9, 0xE0, 0xEF) } },
            { 0x47, new[] { R(Skin, -9, 9, 9, 0x50, 0x5F), R(Armour, -9, 9, 9, 0x90, 0x9F), R(Trim, -9, 9, 9, 0xE0, 0xEF) } },
            { 0x4C, new[] { R(Skin, -9, 9, 9, 0x90, 0x9F), R(Trim, -9, 9, 9, 0xE0, 0xEF), R(Top, -9, 9, 9, 0x70, 0x7F) } },
            { 0x4D, new[] { R(Skin, -9, 9, 9, 0x50, 0x5F), R(Armour, -9, 9, 9, 0xE0, 0xEF), R(Trim, -9, 9, 9, 0x60, 0x6F),
                R(Top, -9, 9, 9, 0xB0, 0xBF), R(Skin, -9, 9, 9, 0x90, 0x9F) } },
            { 0x4E, new[] { R(Skin, -9, 9, 9, 0x90, 0x9F), R(Armour, -9, 9, 9, 0x60, 0x6F), R(Trim, -9, 9, 9, 0x70, 0x7F),
                R(Top, -9, 9, 9, 0xE0, 0xEF) } },
            { 0x50, new[] { R(Skin, -9, 9, 9, 0x90, 0x9F), R(Top, -9, 9, 9, 0x70, 0x7F) } },
            { 0x54, new[] { R(Hair, -9, 9, 9, 0xB0, 0xBF), R(Armour, 0.2f, 9, 9, 0x90, 0x9F), R(Boots, -9, 0.2f, 9, 0x90, 0x9F),
                R(Skin, -9, 9, 9, 0x80, 0x8F), R(Trim, -9, 9, 9, 0xE0, 0xEF), R(Legs, -9, 9, 9, 0x50, 0x5F) } },
            { 0x56, new[] { R(Hair, 0.62f, 9, 9, 0x90, 0x9F), R(Armour, 0.2f, 0.62f, 9, 0x90, 0x9F), R(Boots, -9, 0.2f, 9, 0x90, 0x9F),
                R(Skin, -9, 9, 9, 0x80, 0x8F), R(Trim, -9, 9, 9, 0xE0, 0xEF), R(Legs, -9, 9, 9, 0xA0, 0xAF) } },
            { 0x5D, new[] { R(Skin, -9, 9, 9, 0x80, 0x8F), R(Hair, 0.6f, 9, 9, 0xE0, 0xEF), R(Legs, -9, 0.6f, 9, 0xE0, 0xEF),
                R(Sleeves, -9, 9, 9, 0x40, 0x4F), R(Armour, 0.3f, 9, 9, 0x90, 0x9F), R(Boots, -9, 0.3f, 9, 0x90, 0x9F) } },
            { 0x5E, new[] { R(Skin, 0.25f, 9, 9, 0xE0, 0xEF), R(Boots, -9, 0.25f, 9, 0xE0, 0xEF), R(Sleeves, -9, 9, 9, 0xB0, 0xBF),
                R(Hair, 0.76f, 9, 9, 0x90, 0x9F), R(Armour, 0.45f, 0.76f, 9, 0x90, 0x9F), R(Legs, -9, 0.45f, 9, 0x90, 0x9F) } },
            { 0x5F, new[] { R(Skin, -9, 9, 9, 0xE0, 0xEF), R(Sleeves, -9, 9, 9, 0x50, 0x5F), R(Hair, 0.76f, 9, 9, 0x90, 0x9F),
                R(Armour, 0.45f, 0.76f, 9, 0x90, 0x9F), R(Legs, 0.15f, 0.45f, 9, 0x90, 0x9F), R(Boots, -9, 0.15f, 9, 0x90, 0x9F) } },
            { 0x62, new[] { R(Skin, -9, 9, 9, 0x80, 0x8F), R(Sleeves, -9, 9, 9, 0xB0, 0xBF), R(Boots, -9, 9, 9, 0xA0, 0xAF),
                R(Hair, 0.76f, 9, 9, 0x90, 0x9F), R(Armour, 0.45f, 0.76f, 9, 0x90, 0x9F), R(Legs, -9, 0.45f, 9, 0x90, 0x9F),
                R(Trim, -9, 9, 9, 0xE0, 0xEF) } },
            { 0x68, new[] { R(Skin, -9, 9, 9, 0x80, 0x8F), R(Sleeves, -9, 9, 9, 0xE0, 0xEF), R(Legs, -9, 9, 9, 0x50, 0x5F),
                R(Hair, 0.76f, 9, 9, 0x90, 0x9F), R(Armour, 0.2f, 0.76f, 9, 0x90, 0x9F), R(Boots, -9, 0.2f, 9, 0x90, 0x9F),
                R(Trim, -9, 9, 9, 0x60, 0x6F) } },
            { 0x7F, new[] { R(Armour, -9, 9, 9, 0x60, 0x6F), R(Legs, -9, 9, 9, 0xE0, 0xEF), R(Sleeves, -9, 9, 9, 0x50, 0x5F),
                R(Hair, -9, 9, 9, 0xA0, 0xAF), R(Boots, -9, 9, 9, 0xB0, 0xBF), R(Skin, -9, 9, 9, 0x80, 0x8F), R(Trim, -9, 9, 9, 0x90, 0x9F) } },
            { Second | 0x49, new[] { R(Skin, -9, 9, 9, 0x40, 0x47, 0xB0, 0xB2, 0x80, 0x87, 0xA4, 0xAF), R(Trim, -9, 9, 9, 0xB3, 0xBF, 0xD1, 0xDF),
                R(Armour, -9, 9, 9, 0xC1, 0xCF), R(Trim, -9, 9, 9, 0x30, 0x35, 0x10, 0x19, 0x27, 0x2F) } },
            { Second | 0x4A, new[] { R(Armour, -9, 9, 9, 0xC1, 0xCF), R(Skin, -9, 9, 9, 0x40, 0x47, 0xB0, 0xB2, 0x80, 0x87),
                R(Trim, 0.25f, 9, 9, 0xB3, 0xBF, 0xD1, 0xDF), R(Boots, -9, 0.25f, 9, 0x10, 0x19, 0xB3, 0xBF, 0xD1, 0xDF),
                R(Skin, -9, 9, 9, 0xA4, 0xAF), R(Trim, -9, 9, 9, 0x30, 0x35, 0x10, 0x19, 0x27, 0x2F) } },
            { Second | 0x57, new[] { R(Skin, -9, 9, 9, 0x10, 0x19, 0x90, 0x95, 0x88, 0x8F), R(Hair, -9, 9, 9, 0xC1, 0xCF, 0x0D, 0x0F),
                R(Skin, -9, 9, 9, 0xB0, 0xB2, 0xA4, 0xAF) } },
            { Second | 0x5B, new[] { R(Hair, 0.8f, 9, 0.2f, 0x01, 0x01), R(Hair, 0.88f, 9, 0.2f, 0x76, 0x77, 0x93, 0x95),
                R(Hair, 0.955f, 9, 0.2f, 0x70, 0x77, 0x90, 0x95),
                R(Top, -9, 9, 9, 0x96, 0xA3), R(Sleeves, 0.55f, 0.85f, 9, 0x50, 0x56), R(Legs, -9, 0.55f, 9, 0x50, 0x56),
                R(Trim, -9, 9, 9, 0xC1, 0xCF), R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x90, 0x95, 0x88, 0x8F),
                R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x90, 0x95, 0x88, 0x8F) } },
            { Second | 0x6C, new[] { R(Armour, -9, 9, 9, 0xC1, 0xCF), R(Top, -9, 9, 9, 0x27, 0x2F, 0x30, 0x35), R(Trim, -9, 9, 9, 0x20, 0x26),
                R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x90, 0x95), R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x90, 0x95), R(Skin, 0.14f, 9, 9, 0x69, 0x6F),
                R(Boots, -9, 0.14f, 9, 0x69, 0x6F) } },
            { Second | 0x6E, new[] { R(Armour, -9, 9, 9, 0xC1, 0xCF), R(Top, -9, 9, 9, 0x57, 0x62), R(Trim, -9, 9, 9, 0x36, 0x3F),
                R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x90, 0x95), R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x90, 0x95), R(Skin, 0.14f, 9, 9, 0x69, 0x6F),
                R(Boots, -9, 0.14f, 9, 0x69, 0x6F) } },
            { Second | 0x70, new[] { R(Hair, 0.8f, 9, 0.2f, 0x01, 0x01), R(Hair, 0.88f, 9, 0.2f, 0x76, 0x77, 0x93, 0x95),
                R(Hair, 0.955f, 9, 0.2f, 0x70, 0x77, 0x90, 0x95),
                R(Top, -9, 9, 9, 0x88, 0x8F), R(Skin, 0.845f, 9, 0.12f, 0x90, 0x95), R(Top, 0.14f, 9, 9, 0x90, 0x95),
                R(Boots, -9, 0.14f, 9, 0x90, 0x95), R(Sleeves, 0.55f, 0.85f, 9, 0x50, 0x56), R(Legs, -9, 0.55f, 9, 0x50, 0x56),
                R(Skin, 0.14f, 9, 9, 0x70, 0x77), R(Boots, -9, 0.14f, 9, 0x70, 0x77), R(Skin, 0.14f, 9, 9, 0x69, 0x6F),
                R(Boots, -9, 0.14f, 9, 0x69, 0x6F) } },
            { Second | 0x71, new[] { R(Hair, 0.6f, 9, 0.14f, 0x01, 0x01),
                R(Legs, -9, 0.5f, 9, 0x96, 0xA3), R(Sleeves, 0.5f, 0.8f, 9, 0x96, 0xA3), R(Top, -9, 9, 9, 0x80, 0x87),
                R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x69, 0x6F), R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x69, 0x6F), R(Top, -9, 9, 9, 0x7F, 0x7F) } },
            { Second | 0x72, new[] { R(Hair, 0.8f, 9, 0.2f, 0x01, 0x01), R(Hair, 0.88f, 9, 0.2f, 0x76, 0x77, 0x93, 0x95),
                R(Hair, 0.955f, 9, 0.2f, 0x70, 0x77, 0x90, 0x95),
                R(Top, -9, 9, 9, 0x96, 0xA3), R(Sleeves, 0.55f, 0.85f, 9, 0xD1, 0xDF), R(Legs, -9, 0.55f, 9, 0xD1, 0xDF),
                R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x90, 0x95, 0x88, 0x8F), R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x90, 0x95, 0x88, 0x8F) } },
            { Second | 0x73, new[] { R(Top, -9, 9, 9, 0x90, 0x95, 0x10, 0x19), R(Skin, 0.12f, 9, 0.13f, 0x70, 0x77),
                R(Boots, -9, 0.12f, 9, 0x70, 0x77), R(Trim, -9, 9, 9, 0x70, 0x77), R(Skin, 0.12f, 9, 9, 0x69, 0x6F, 0x63, 0x68),
                R(Boots, -9, 0.12f, 9, 0x69, 0x6F, 0x63, 0x68), R(Trim, -9, 9, 9, 0xC1, 0xCF, 0x96, 0xA3) } },
            { Second | 0x74, new[] { R(Hair, 0.62f, 9, 0.2f, 0x01, 0x01, 0xBE, 0xBF, 0x91, 0x91),
                R(Top, -9, 9, 9, 0x10, 0x19), R(Trim, -9, 9, 9, 0xB3, 0xBF),
                R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x90, 0x95), R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x90, 0x95),
                R(Skin, 0.12f, 9, 9, 0x69, 0x6F, 0x63, 0x68), R(Boots, -9, 0.12f, 9, 0x69, 0x6F, 0x63, 0x68) } },
            { Second | 0x75, new[] { R(Top, -9, 9, 9, 0x96, 0xA3), R(Trim, -9, 9, 9, 0x20, 0x26), R(Skin, 0.12f, 9, 0.13f, 0x70, 0x77),
                R(Boots, -9, 0.12f, 9, 0x70, 0x77), R(Trim, -9, 9, 9, 0x70, 0x77), R(Skin, 0.12f, 9, 9, 0x69, 0x6F, 0x63, 0x68),
                R(Boots, -9, 0.12f, 9, 0x69, 0x6F, 0x63, 0x68) } },
            { Second | 0x76, new[] { R(Hair, 0.62f, 9, 0.2f, 0x01, 0x01, 0xBE, 0xBF, 0x91, 0x91),
                R(Top, -9, 9, 9, 0x96, 0xA3), R(Trim, -9, 9, 9, 0xB3, 0xBF),
                R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x90, 0x95), R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x90, 0x95),
                R(Skin, 0.12f, 9, 9, 0x69, 0x6F, 0x63, 0x68), R(Boots, -9, 0.12f, 9, 0x69, 0x6F, 0x63, 0x68) } },
            { Second | 0x77, new[] { R(Hair, 0.62f, 9, 0.2f, 0x01, 0x01, 0xBE, 0xBF),
                R(Top, -9, 9, 9, 0x20, 0x26), R(Trim, -9, 9, 9, 0xB3, 0xBF),
                R(Skin, 0.14f, 9, 9, 0x90, 0x95), R(Boots, -9, 0.14f, 9, 0x90, 0x95) } },
            { Second | 0x78, new[] { R(Hair, 0.76f, 9, 0.2f, 0x01, 0x01, 0x77, 0x77), R(Hair, 0.95f, 9, 0.2f, 0x70, 0x77),
                R(Top, -9, 9, 9, 0xA4, 0xAF, 0x40, 0x47), R(Sleeves, 0.5f, 9, 9, 0x96, 0xA3), R(Trim, -9, 0.5f, 9, 0x96, 0xA3),
                R(Trim, -9, 9, 9, 0xB0, 0xB2, 0xB3, 0xBF, 0x36, 0x3F), R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x69, 0x6F, 0x90, 0x95),
                R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x69, 0x6F, 0x90, 0x95) } },
            { Second | 0x79, new[] { R(Armour, -9, 9, 9, 0xC1, 0xCF), R(Top, -9, 9, 9, 0xA4, 0xAF, 0x40, 0x47, 0xB0, 0xB2),
                R(Trim, -9, 9, 9, 0xB3, 0xBF), R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x90, 0x95), R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x90, 0x95),
                R(Skin, 0.14f, 9, 9, 0x69, 0x6F), R(Boots, -9, 0.14f, 9, 0x69, 0x6F), R(Trim, -9, 9, 9, 0x36, 0x3F) } },
            { Second | 0x7A, new[] { R(Hair, 0.76f, 0.93f, 0.2f, 0x10, 0x19),
                R(Top, -9, 9, 9, 0x57, 0x62), R(Legs, -9, 0.4f, 9, 0x20, 0x26), R(Sleeves, 0.4f, 9, 9, 0x20, 0x26),
                R(Trim, -9, 9, 9, 0x10, 0x19), R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0xD1, 0xDF, 0x80, 0x87, 0x90, 0x95),
                R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0xD1, 0xDF, 0x80, 0x87, 0x90, 0x95) } },
            { Second | 0x7B, new[] { R(Hair, 0.76f, 9, 0.2f, 0x01, 0x01, 0x77, 0x77), R(Hair, 0.95f, 9, 0.2f, 0x70, 0x77),
                R(Top, -9, 9, 9, 0xC1, 0xCF), R(Sleeves, 0.5f, 9, 9, 0x96, 0xA3), R(Trim, -9, 0.5f, 9, 0x96, 0xA3),
                R(Trim, -9, 9, 9, 0xB3, 0xBF), R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x69, 0x6F, 0x90, 0x95),
                R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x69, 0x6F, 0x90, 0x95) } },
            { Second | 0x7E, new[] { R(Hair, 0.6f, 9, 0.14f, 0x01, 0x01),
                R(Legs, -9, 0.5f, 9, 0x96, 0xA3), R(Sleeves, 0.5f, 0.8f, 9, 0x96, 0xA3), R(Top, -9, 9, 9, 0xC1, 0xCF),
                R(Skin, 0.14f, 9, 9, 0x70, 0x77, 0x69, 0x6F), R(Boots, -9, 0.14f, 9, 0x70, 0x77, 0x69, 0x6F) } },
        };

        private static readonly Dictionary<int, string> Labels = new Dictionary<int, string>
        {
            { (0x54 << 4) | Hair, "Beard" },
            { (0x56 << 4) | Hair, "Beard" },
            { (0x46 << 4) | Top, "Cloth" },
            { (0x47 << 4) | Top, "Cloth" },
            { (0x4C << 4) | Top, "Cloth" },
            { (0x4E << 4) | Top, "Cloth" },
            { (0x50 << 4) | Top, "Cloth" },
            { (0x4D << 4) | Top, "Cloth" },
            { (0x4D << 4) | Trim, "Club" },
            { (Second | 0x5B << 4) | Top, "Tunic" },
            { (Second | 0x70 << 4) | Top, "Tunic" },
            { (Second | 0x72 << 4) | Top, "Tunic" },
            { (Second | 0x6C << 4) | Top, "Tabard" },
            { (Second | 0x6E << 4) | Top, "Tabard" },
            { (Second | 0x79 << 4) | Top, "Tabard" },
            { (Second | 0x78 << 4) | Top, "Dress" },
            { (Second | 0x7B << 4) | Top, "Dress" },
            { (Second | 0x73 << 4) | Top, "Robe" },
            { (Second | 0x74 << 4) | Top, "Robe" },
            { (Second | 0x75 << 4) | Top, "Robe" },
            { (Second | 0x76 << 4) | Top, "Robe" },
            { (Second | 0x77 << 4) | Top, "Robe" },
            { (Second | 0x74 << 4) | Trim, "Staff" },
            { (Second | 0x76 << 4) | Trim, "Staff" },
            { (Second | 0x77 << 4) | Trim, "Staff" },
            { (Second | 0x71 << 4) | Legs, "Skirt" },
            { (Second | 0x7E << 4) | Legs, "Skirt" },
            { (Second | 0x49 << 4) | Trim, "Leather" },
            { (Second | 0x4A << 4) | Trim, "Leather" },
            { (Second | 0x57 << 4) | Skin, "Fur" },
            { (Second | 0x57 << 4) | Hair, "Ruff" },
        };

        // What a figure's front picture shows: its parts and their average color (the swatches and where the hue slider stands).
        public sealed class Figure
        {
            public int Key;
            public readonly bool[] Has = new bool[Parts];
            public readonly Color32[] Average = new Color32[Parts];

            public string Name(int piPart)
            {
                return Labels.TryGetValue((Key << 4) | piPart, out string lsName) ? lsName : PartNames[piPart];
            }
        }

        public static string PartName(int piPart)
        {
            return PartNames[piPart];
        }

        // The creature art a figure is drawn from, and the pictures it needs from it.
        private sealed class Art
        {
            public int Key;
            public int Height; // the front picture's rows above the feet
            public DataImport Data;
            public int FrameWidth, FrameHeight, HotspotX, HotspotY;
            public byte[] Pixels, Palette;
        }

        private static Art fArt(DataImport pOData, bool pbSecondGame, int piObjectId)
        {
            if (pOData == null)
                return null;

            bool lbOther = CoopLook.IsOtherGame(piObjectId);
            bool lbSecondArt = pbSecondGame != lbOther;
            DataImport lOData = lbOther ? CoopOtherGame.Data : pOData;
            int liId = piObjectId & 0xFF;
            Art lOArt = new Art { Key = liId | (lbSecondArt ? Second : 0), Data = lOData };

            if (lOData == null || !Rules.ContainsKey(lOArt.Key))
                return null;

            if (lbSecondArt)
            {
                UWCritterArtUw2 lOPictures = lbOther ? CoopOtherGame.SecondArt : lOData.GameData != null ? lOData.GameData.CritterArtUw2 : null;
                int liType = liId - UWCritterAnimations.NpcFirstObjectId;
                int liMap = lOPictures != null && lOPictures.IsLoaded ? lOPictures.MapOf(liType) : UWCritterArtUw2.NoMap;

                if (liMap == UWCritterArtUw2.NoMap)
                    return null;

                int liFrame = lOPictures.SequenceBytes(liMap, 0, FrontView)[0];
                UWCritterArtUw2.Page lOPage = lOPictures.GetPage(liMap, lOPictures.PageOfFrame(liMap, liFrame));

                if (lOPage == null || !lOPage.Frames.TryGetValue(liFrame, out UWCritterArtUw2.Frame lOFrame) || lOFrame.Pixels == null)
                    return null;

                int liPalette = lOPictures.PaletteOf(liType);

                lOArt.Palette = liPalette >= 0 && liPalette < lOPage.Palettes.Length ? lOPage.Palettes[liPalette] : lOPage.Palettes[0];
                lOArt.Pixels = lOFrame.Pixels;
                lOArt.FrameWidth = lOFrame.Width;
                lOArt.FrameHeight = lOFrame.Height;
                lOArt.HotspotX = lOFrame.HotspotX;
                lOArt.HotspotY = lOFrame.HotspotY;
            }
            else
            {
                UWCritterAnimations lOPictures = lbOther ? CoopOtherGame.FirstArt : lOData.CritterAnimations;
                int liAnimation = lOPictures != null && lOPictures.IsLoaded ? lOPictures.GetAnimationForObject(liId) : -1;
                UWCritterAnimations.Page lOPage = liAnimation >= 0 ? lOPictures.GetPage(liAnimation, 1) : null;

                if (lOPage == null || lOPage.SlotSegments == null || lOPage.AuxPalettes == null || lOPage.AuxPalettes.Length == 0)
                    return null;

                int liSlot = UWCritterAnimations.SlotIdleFirstDirection + FrontView - lOPage.SlotBase;

                if (liSlot < 0 || liSlot >= lOPage.SlotSegments.Length || lOPage.SlotSegments[liSlot] >= lOPage.Segments.Length)
                    return null;

                int liFrame = lOPage.Segments[lOPage.SlotSegments[liSlot]][0];
                UWCritterAnimations.Frame lOFrame = liFrame < lOPage.Frames.Length ? lOPage.Frames[liFrame] : null;

                if (lOFrame == null || lOFrame.Pixels == null)
                    return null;

                int liAux = lOPictures.GetAuxPaletteForObject(liId);

                lOArt.Palette = liAux >= 0 && liAux < lOPage.AuxPalettes.Length ? lOPage.AuxPalettes[liAux] : lOPage.AuxPalettes[0];
                lOArt.Pixels = lOFrame.Pixels;
                lOArt.FrameWidth = lOFrame.Width;
                lOArt.FrameHeight = lOFrame.Height;
                lOArt.HotspotX = lOFrame.HotspotX;
                lOArt.HotspotY = lOFrame.HotspotY;
            }

            lOArt.Height = Mathf.Max(1, lOArt.HotspotY);

            return lOArt;
        }

        private static int fPartAt(Rule[] pORules, int piSlot, float pfAbove, float pfAside)
        {
            foreach (Rule lORule in pORules)
            {
                if (pfAbove <= lORule.Above || pfAbove > lORule.UpTo || pfAside > lORule.Aside)
                    continue;

                for (int liAt = 0; liAt + 1 < lORule.Slots.Length; liAt += 2)
                {
                    if (piSlot >= lORule.Slots[liAt] && piSlot <= lORule.Slots[liAt + 1])
                        return lORule.Part;
                }
            }

            return -1;
        }

        // The parts of a figure; null where it has none tagged.
        public static Figure FigureParts(DataImport pOData, bool pbSecondGame, int piObjectId)
        {
            Art lOArt = fArt(pOData, pbSecondGame, piObjectId);

            if (lOArt == null)
                return null;

            Figure lOFigure = new Figure { Key = lOArt.Key };
            UWPalette lOPalette = lOArt.Data.Palettes.GetPalette(0);
            Rule[] lORules = Rules[lOArt.Key];
            Vector4[] lOSums = new Vector4[Parts];

            for (int liRow = 0; liRow < lOArt.FrameHeight; liRow++)
            {
                for (int liX = 0; liX < lOArt.FrameWidth; liX++)
                {
                    int liAt = (liRow * lOArt.FrameWidth) + liX;
                    int liIndex = liAt < lOArt.Pixels.Length ? lOArt.Pixels[liAt] : 0;
                    int liSlot = liIndex < lOArt.Palette.Length ? lOArt.Palette[liIndex] : 0;

                    if (liSlot == 0)
                        continue;

                    int liPart = fPartAt(lORules, liSlot, (lOArt.HotspotY - liRow) / (float)lOArt.Height,
                        Mathf.Abs(liX - lOArt.HotspotX) / (float)lOArt.Height);

                    if (liPart >= 0)
                        lOSums[liPart] += new Vector4(lOPalette.Red[liSlot], lOPalette.Green[liSlot], lOPalette.Blue[liSlot], 1f);
                }
            }

            for (int liPart = 0; liPart < Parts; liPart++)
            {
                if (lOSums[liPart].w <= 0f)
                    continue;

                Vector4 lOMean = lOSums[liPart] / lOSums[liPart].w;

                lOFigure.Has[liPart] = true;
                lOFigure.Average[liPart] = new Color32((byte)lOMean.x, (byte)lOMean.y, (byte)lOMean.z, 255);
            }

            return lOFigure;
        }

        private const float Black = 0.08f;       // darker has no color of its own (the second game's black is a touch blue)
        private const float TintedBlack = 0.18f; // how light a black given a hue becomes
        private const float Lift = 0.35f;        // what the highest brightness adds to black

        // A drawn color as the part's settings make it.
        public static Color32 Adjust(Color32 pODrawn, CoopPartColour pOColour)
        {
            Color.RGBToHSV(pODrawn, out float lfHue, out float lfSaturation, out float lfValue);

            bool lbBlack = lfValue < Black;

            if (lbBlack)
                lfSaturation = 0f;

            if (pOColour.Hue > 0)
            {
                lfHue = (pOColour.Hue - 1) / (float)HueSteps;

                // A grey has no color of its own to turn: it takes one.
                if (lfSaturation < 0.18f)
                    lfSaturation = 0.55f;

                if (lbBlack)
                    lfValue = TintedBlack;
            }

            float lfBrighter = pOColour.Brightness / (float)CoopPartColour.Drawn;

            lfSaturation = Mathf.Clamp01(lfSaturation * pOColour.Saturation / CoopPartColour.Drawn);
            lfValue = Mathf.Clamp01((lfValue * lfBrighter) + (Mathf.Max(0f, lfBrighter - 1f) * Lift * (1f - lfValue)));

            Color32 lOResult = Color.HSVToRGB(lfHue, lfSaturation, lfValue);

            lOResult.a = 255;

            return lOResult;
        }

        // The original view draws palette slots: a color there is the nearest of them.
        public static bool IsOriginalView => UWRenderPathHost.Mode == UnderworldRevisited.UWSettings.RenderModeEnum.Palette;

        // The painter of a figure's pictures; null where nothing is changed or nothing is tagged. pbOnPalette: for pictures
        // shown flat in the original view (the world's own renderer takes the slots, which are the nearest either way).
        public static UWCritterPaint PaintFor(DataImport pOData, bool pbSecondGame, int piObjectId, CoopPartColour[] pOColours, bool pbOnPalette)
        {
            if (pOColours == null || Array.TrueForAll(pOColours, c => c.IsDrawn))
                return null;

            Art lOArt = fArt(pOData, pbSecondGame, piObjectId);

            if (lOArt == null)
                return null;

            return new Painter(Rules[lOArt.Key], lOArt.Height, (CoopPartColour[])pOColours.Clone(), pOData.Palettes.GetPalette(0), pbOnPalette);
        }

        private sealed class Painter : UWCritterPaint
        {
            private readonly Rule[] mORules;
            private readonly float mfHeight;
            private readonly CoopPartColour[] mOColours;
            private readonly UWPalette mOPalette;
            private readonly bool mbOnPalette;

            // By part and slot: the color and the slot nearest it.
            private readonly Dictionary<int, KeyValuePair<Color32, byte>> mOMade = new Dictionary<int, KeyValuePair<Color32, byte>>();

            public Painter(Rule[] pORules, int piHeight, CoopPartColour[] pOColours, UWPalette pOPalette, bool pbOnPalette)
            {
                mORules = pORules;
                mfHeight = piHeight;
                mOColours = pOColours;
                mOPalette = pOPalette;
                mbOnPalette = pbOnPalette;
            }

            public override bool Paint(int piX, int piRow, int piHotspotX, int piHotspotY, int piSource, ref int piSlot, out Color32 pOColour)
            {
                pOColour = default;

                int liPart = fPartAt(mORules, piSource, (piHotspotY - piRow) / mfHeight, Mathf.Abs(piX - piHotspotX) / mfHeight);

                // (The see-through slots stay the game's.)
                if (liPart < 0 || mOColours[liPart].IsDrawn || piSlot <= 0 || piSlot > 255 || UWTransparencyTables.TryGetFadeTable(piSlot, out _))
                    return false;

                int liKey = (liPart << 8) | piSlot;

                if (!mOMade.TryGetValue(liKey, out KeyValuePair<Color32, byte> lOMade))
                {
                    Color32 lODrawn = new Color32(mOPalette.Red[piSlot], mOPalette.Green[piSlot], mOPalette.Blue[piSlot], 255);
                    Color32 lOSet = Adjust(lODrawn, mOColours[liPart]);
                    byte lyNearest = CoopLook.NearestSlot(mOPalette, lOSet);

                    if (mbOnPalette)
                        lOSet = new Color32(mOPalette.Red[lyNearest], mOPalette.Green[lyNearest], mOPalette.Blue[lyNearest], 255);

                    lOMade = new KeyValuePair<Color32, byte>(lOSet, lyNearest);
                    mOMade[liKey] = lOMade;
                }

                pOColour = lOMade.Key;
                piSlot = lOMade.Value;

                return true;
            }
        }
    }
}
