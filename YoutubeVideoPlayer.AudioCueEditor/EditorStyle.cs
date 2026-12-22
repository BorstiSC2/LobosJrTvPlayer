using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace YouTubeVideoPlayer.CueEditor
{
    /// <summary>The look of the player's playlist dialog: grey surface, white list, flat bordered buttons sized from the font.</summary>
    internal static class EditorStyle
    {
        public static readonly Color Surface = Color.FromArgb(243, 243, 243);

        private static readonly Color Border = Color.FromArgb(208, 208, 208);
        private static readonly Color Accent = Color.FromArgb(46, 139, 87);

        public static Icon? LoadIcon()
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
            return stream == null ? null : new Icon(stream);
        }

        public static Button CreateButton(string name, string text, EventHandler onClick)
        {
            var button = new Button
            {
                Name = name,
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(6, 3, 6, 3),
                Margin = new Padding(0, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(235, 235, 235);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(222, 222, 222);
            button.Click += onClick;
            return button;
        }

        /// <summary>Green while the button can be used: the one that matters most.</summary>
        public static void MakePrimary(Button button)
        {
            void Update()
            {
                button.BackColor = button.Enabled ? Accent : Color.FromArgb(235, 235, 235);
                button.ForeColor = button.Enabled ? Color.White : SystemColors.GrayText;
                button.FlatAppearance.BorderColor = button.Enabled ? Accent : Border;
            }

            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(38, 115, 72);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(30, 95, 60);
            button.EnabledChanged += (_, _) => Update();
            Update();
        }

        public static Label CreateLabel(string text) => new()
        {
            Text = text,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 12, 6)
        };

        public static void UseExplorerTheme(ListView list) =>
            list.HandleCreated += (_, _) => SetWindowTheme(list.Handle, "Explorer", null);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string? pszSubIdList);
    }
}
