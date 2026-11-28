using Server.MirForms.Localization;

namespace Server
{
    public partial class ChangePasswordDialog : Form
    {
        public ChangePasswordDialog()
        {
            InitializeComponent();
           GuiText.Apply(this);

            PasswordTextBox.MaxLength = Globals.MaxPasswordLength;
        }
    }
}
