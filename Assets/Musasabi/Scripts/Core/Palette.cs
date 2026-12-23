using UnityEngine;

namespace Musasabi
{
    /// <summary>
    /// アートバイブル。
    /// 画風: 光に満ちた湿地の巨木の森。キャラクターはくっきりしたセル塗り+輪郭線、背景は情報量の多い質感を柔らかい段階光で見せる。
    /// 光: 低めの暖かい太陽と、青緑の影の照り返し。遠景は緑がかった霞に溶ける。
    /// 色はすべてここから取る。
    /// </summary>
    public static class Palette
    {
        public static readonly Color Leaf      = Hex(0x6FAE3C); // 葉・草
        public static readonly Color Bark      = Hex(0xB4703C); // 幹・根
        public static readonly Color Cliff     = Hex(0xA5573A); // 崖
        public static readonly Color Pond      = Hex(0x2F8F7C); // 水
        public static readonly Color Haze      = Hex(0xCFE3C0); // 霞
        public static readonly Color Shadow    = Hex(0x3C5A6B); // 影(黒は使わない)
        public static readonly Color Ink       = Hex(0x3A2418); // 輪郭線・文字
        public static readonly Color Cream     = Hex(0xFFF4DC); // 腹毛・明るい文字
        public static readonly Color Accent    = Hex(0xFFB52E); // どんぐり・得点
        public static readonly Color Danger    = Hex(0xF0563C); // 残り時間・被弾

        /// <summary>プレイヤーごとの色(スカーフ・UI・巣の旗)</summary>
        public static readonly Color[] Team =
        {
            Hex(0xF25C3B), Hex(0x2F9BE0), Hex(0xF2B21D), Hex(0xA35BD6)
        };
        /// <summary>毛色</summary>
        public static readonly Color[] Fur =
        {
            Hex(0xC27E53), Hex(0x8FA0B4), Hex(0xE3B064), Hex(0x8A6A78)
        };
        public static readonly Color[] FurDark =
        {
            Hex(0x8E5033), Hex(0x55637C), Hex(0xB4743A), Hex(0x563C50)
        };
        public static readonly Color[] FurCream =
        {
            Hex(0xFCDDB6), Hex(0xF2F1EC), Hex(0xFFF0CC), Hex(0xF3D9D6)
        };

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
        public static Color A(this Color c, float a) { c.a = a; return c; }
    }
}
