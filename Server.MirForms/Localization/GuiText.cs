using Shared.Localization;
using System.Windows.Forms;

namespace Server.MirForms.Localization
{
    /// <summary>
    /// The server GUI's one translation seam. The designer files stay canonical English; this
    /// rewrites their text at construction time from <c>Localization\Gui.&lt;Language&gt;.json</c>.
    /// A missing entry, a missing file or malformed JSON all fall back to the English literal, so a
    /// broken locale can never break the server console. See
    /// docs/adr/0006-server-gui-localization.md.
    /// </summary>
    public static class GuiText
    {
        private static TextDictionary _text = TextDictionary.Empty;

        /// <summary>How many translations are loaded; zero means the GUI runs in English.</summary>
        public static int Count => _text.Count;

        public static void Load(string language)
        {
            if (string.IsNullOrEmpty(language)) return;
            if (string.Equals(language, "English", StringComparison.OrdinalIgnoreCase)) return;

            var path = Path.Combine(@".\Localization\", "Gui." + language + ".json");
            _text = TextDictionary.LoadFile(path);

            if (_text.Count == 0)
            {
                Logger.GetLogger(LogType.Server).Error("GUI translation " + path + " is missing or unreadable; the server GUI stays in English.");
            }
        }

        /// <summary>Translates a literal, or returns it unchanged when there is no entry.</summary>
        public static string T(string english) => _text.Translate(english);

        /// <summary>Translates a template, then formats it with <paramref name="arguments"/>.</summary>
        public static string T(string template, params object[] arguments) => _text.Format(template, arguments);

        /// <summary>Rewrites the text a form or control already holds. Safe to call once per construction.</summary>
        public static void Apply(System.Windows.Forms.Control root)
        {
            if (root == null) return;

            if (ShowsCaption(root)) root.Text = T(root.Text);

            ApplyToChildren(root);
        }

        private static void ApplyToChildren(System.Windows.Forms.Control parent)
        {
            foreach (System.Windows.Forms.Control child in parent.Controls)
            {
                if (ShowsCaption(child)) child.Text = T(child.Text);

                if (child is ListView listView) ApplyToColumns(listView);
                if (child is DataGridView grid) ApplyToColumns(grid);
                if (child is ToolStrip toolStrip) ApplyToItems(toolStrip.Items);

                ApplyToChildren(child);
            }
        }

        private static void ApplyToColumns(ListView listView)
        {
            foreach (ColumnHeader column in listView.Columns)
            {
                column.Text = T(column.Text);
            }
        }

        private static void ApplyToColumns(DataGridView grid)
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                column.HeaderText = T(column.HeaderText);
            }
        }

        private static void ApplyToItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                if (ShowsCaption(item)) item.Text = T(item.Text);

                if (item is ToolStripDropDownItem dropDown && dropDown.HasDropDownItems)
                {
                    ApplyToItems(dropDown.DropDownItems);
                }
            }
        }

        /// <summary>
        /// Only controls that paint their text are translated. Text boxes, combo boxes and grids are
        /// left alone: their text is data, not a caption, and rewriting it would corrupt a value.
        /// </summary>
        private static bool ShowsCaption(System.Windows.Forms.Control control)
        {
            return control is Form
                || control is Label
                || control is Button
                || control is CheckBox
                || control is RadioButton
                || control is GroupBox
                || control is TabPage;
        }

        private static bool ShowsCaption(ToolStripItem item)
        {
            return item is ToolStripMenuItem
                || item is ToolStripLabel
                || item is ToolStripStatusLabel
                || item is ToolStripButton;
        }
    }
}
