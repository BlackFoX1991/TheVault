using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace TheVault.WinForms
{
    public partial class AboutDiag : Form
    {
        public AboutDiag()
        {
            InitializeComponent();
            label1.Text = $"TheVault {TheVault.VaultVersion.Display}{Environment.NewLine}© 2026 Artur Loewen{Environment.NewLine}{Environment.NewLine}Secured, structurized and virtual file system";
        }

        private void linkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            if (MessageBox.Show("Do you want copy the URL to the clipboard ?", "Copy URL", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                Clipboard.SetText("https://github.com/BlackFoX1991/TheVault");
                MessageBox.Show("The URL has been copied to the clipboard.", "Link Copied", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}
