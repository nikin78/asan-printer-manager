using System;
using System.Drawing;

namespace AsanPrinterManager.UI
{
    public static class UiTheme
    {
        // Core palette tokens aligned with asan-desktop-ui SKILL.md
        public static readonly Color HeaderBg = Color.FromArgb(0, 86, 88);          // #005658
        public static readonly Color HeaderSubFg = Color.FromArgb(202, 232, 231);   // #CAE8E7
        public static readonly Color HeaderUtilBg = Color.FromArgb(16, 112, 114);   // #107072
        public static readonly Color HeaderUtilBorder = Color.FromArgb(95, 170, 169); // #5FAAA9

        public static readonly Color AsanGreen = Color.FromArgb(0, 103, 105);       // #006769
        public static readonly Color AsanDeep = Color.FromArgb(0, 77, 79);          // #004D4F
        public static readonly Color AsanOrangeLine = Color.FromArgb(246, 139, 31); // #F68B1F
        public static readonly Color AsanOrange = Color.FromArgb(224, 112, 8);      // #E07008
        public static readonly Color AsanOrangeDeep = Color.FromArgb(191, 90, 4);   // #BF5A04

        public static readonly Color GridHeadBg = Color.FromArgb(11, 79, 81);       // #0B4F51
        public static readonly Color CanvasBg = Color.FromArgb(231, 238, 238);      // #E7EEEE
        public static readonly Color CardBg = Color.FromArgb(255, 255, 255);        // #FFFFFF
        public static readonly Color RowAltBg = Color.FromArgb(244, 248, 248);      // #F4F8F8
        public static readonly Color MetaBarBg = Color.FromArgb(237, 243, 243);     // #EDF3F3
        public static readonly Color TabInactiveBg = Color.FromArgb(217, 231, 230); // #D9E7E6

        public static readonly Color Border = Color.FromArgb(198, 212, 211);        // #C6D4D3
        public static readonly Color GridLine = Color.FromArgb(211, 223, 223);      // #D3DFDF
        public static readonly Color BorderBtn = Color.FromArgb(142, 165, 164);     // #8EA5A4

        public static readonly Color InkPrimary = Color.FromArgb(20, 34, 35);       // #142223
        public static readonly Color InkSecondary = Color.FromArgb(47, 66, 68);     // #2F4244
        public static readonly Color InkMuted = Color.FromArgb(80, 99, 101);        // #506365

        public static readonly Color DisabledBg = Color.FromArgb(241, 243, 243);    // #F1F3F3
        public static readonly Color DisabledFg = Color.FromArgb(148, 160, 162);    // #94A0A2
        public static readonly Color DisabledBorder = Color.FromArgb(192, 204, 204); // #C0CCCC

        // 5-Color Semantic Tokens
        public static readonly Color OkText = Color.FromArgb(0, 77, 79);            // #004D4F
        public static readonly Color OkBg = Color.FromArgb(228, 242, 241);          // #E4F2F1
        public static readonly Color OkBorder = Color.FromArgb(95, 160, 158);       // #5FA09E
        public static readonly Color OnlineBadgeBg = Color.FromArgb(20, 138, 94);   // #148A5E

        public static readonly Color InfoText = Color.FromArgb(2, 128, 168);        // #0280A8
        public static readonly Color InfoBg = Color.FromArgb(226, 243, 249);        // #E2F3F9
        public static readonly Color InfoBorder = Color.FromArgb(124, 192, 214);    // #7CC0D6

        public static readonly Color SpecialText = Color.FromArgb(98, 36, 198);     // #6224C6
        public static readonly Color SpecialBg = Color.FromArgb(242, 236, 255);     // #F2ECFF
        public static readonly Color SpecialBorder = Color.FromArgb(194, 166, 240); // #C2A6F0

        public static readonly Color WarnText = Color.FromArgb(154, 71, 0);         // #9A4700
        public static readonly Color WarnBg = Color.FromArgb(255, 241, 222);        // #FFF1DE
        public static readonly Color WarnBorder = Color.FromArgb(224, 156, 82);     // #E09C52

        public static readonly Color DangerText = Color.FromArgb(158, 38, 28);      // #9E261C
        public static readonly Color DangerBadge = Color.FromArgb(192, 57, 43);     // #C0392B
        public static readonly Color DangerBg = Color.FromArgb(253, 236, 234);      // #FDECEA
        public static readonly Color DangerBorder = Color.FromArgb(217, 130, 121);  // #D98279

        public static readonly Font FontTitle = new Font("맑은 고딕", 12.5f, FontStyle.Bold);
        public static readonly Font FontSection = new Font("맑은 고딕", 10f, FontStyle.Bold);
        public static readonly Font FontTabActive = new Font("맑은 고딕", 9.5f, FontStyle.Bold);
        public static readonly Font FontTabInactive = new Font("맑은 고딕", 9.5f, FontStyle.Regular);
        public static readonly Font FontBody = new Font("맑은 고딕", 9f, FontStyle.Regular);
        public static readonly Font FontBodyBold = new Font("맑은 고딕", 9f, FontStyle.Bold);
        public static readonly Font FontSmall = new Font("맑은 고딕", 8.5f, FontStyle.Regular);
        public static readonly Font FontSmallBold = new Font("맑은 고딕", 8.5f, FontStyle.Bold);
        public static readonly Font FontMono = new Font("Consolas", 8.5f, FontStyle.Regular);
    }
}
