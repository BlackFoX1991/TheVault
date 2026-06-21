namespace TheVault.WinForms;

partial class LockDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label titleLabel = null!;
    private Label vaultLabel = null!;
    private TableLayoutPanel formTableLayoutPanel = null!;
    private Label passwordLabel = null!;
    private TextBox passwordTextBox = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
    private Button unlockButton = null!;
    private Button exitButton = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components is not null)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        rootTableLayoutPanel = new TableLayoutPanel();
        titleLabel = new Label();
        vaultLabel = new Label();
        formTableLayoutPanel = new TableLayoutPanel();
        passwordLabel = new Label();
        passwordTextBox = new TextBox();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        unlockButton = new Button();
        exitButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        formTableLayoutPanel.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(titleLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(vaultLabel, 0, 1);
        rootTableLayoutPanel.Controls.Add(formTableLayoutPanel, 0, 2);
        rootTableLayoutPanel.Controls.Add(buttonFlowLayoutPanel, 0, 3);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(30, 34);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 4;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(825, 464);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // titleLabel
        // 
        titleLabel.AutoSize = true;
        titleLabel.Dock = DockStyle.Fill;
        titleLabel.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        titleLabel.Location = new Point(0, 0);
        titleLabel.Margin = new Padding(0, 0, 0, 17);
        titleLabel.Name = "titleLabel";
        titleLabel.Size = new Size(825, 45);
        titleLabel.TabIndex = 0;
        titleLabel.Text = "Session locked";
        // 
        // vaultLabel
        // 
        vaultLabel.AutoSize = true;
        vaultLabel.Dock = DockStyle.Fill;
        vaultLabel.ForeColor = SystemColors.GrayText;
        vaultLabel.Location = new Point(0, 62);
        vaultLabel.Margin = new Padding(0, 0, 0, 26);
        vaultLabel.Name = "vaultLabel";
        vaultLabel.Size = new Size(825, 32);
        vaultLabel.TabIndex = 1;
        vaultLabel.Text = "Enter the vault password to continue.";
        // 
        // formTableLayoutPanel
        // 
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 223F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(passwordLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(passwordTextBox, 1, 0);
        formTableLayoutPanel.AutoSize = true;
        formTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        formTableLayoutPanel.Dock = DockStyle.Fill;
        formTableLayoutPanel.Location = new Point(0, 120);
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 26);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 1;
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.Size = new Size(825, 213);
        formTableLayoutPanel.TabIndex = 2;
        // 
        // passwordLabel
        // 
        passwordLabel.Anchor = AnchorStyles.Left;
        passwordLabel.AutoSize = true;
        passwordLabel.Location = new Point(0, 90);
        passwordLabel.Margin = new Padding(0, 0, 22, 0);
        passwordLabel.Name = "passwordLabel";
        passwordLabel.Size = new Size(173, 32);
        passwordLabel.TabIndex = 0;
        passwordLabel.Text = "Vault password";
        // 
        // passwordTextBox
        // 
        passwordTextBox.Dock = DockStyle.Fill;
        passwordTextBox.Location = new Point(223, 0);
        passwordTextBox.Margin = new Padding(0);
        passwordTextBox.Name = "passwordTextBox";
        passwordTextBox.Size = new Size(602, 39);
        passwordTextBox.TabIndex = 0;
        passwordTextBox.UseSystemPasswordChar = true;
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.Controls.Add(unlockButton);
        buttonFlowLayoutPanel.Controls.Add(exitButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(0, 359);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(825, 105);
        buttonFlowLayoutPanel.TabIndex = 3;
        // 
        // unlockButton
        // 
        unlockButton.AutoSize = true;
        unlockButton.Location = new Point(630, 0);
        unlockButton.Margin = new Padding(0, 0, 15, 0);
        unlockButton.Name = "unlockButton";
        unlockButton.Size = new Size(180, 90);
        unlockButton.TabIndex = 0;
        unlockButton.Text = "Unlock";
        unlockButton.UseVisualStyleBackColor = true;
        unlockButton.Click += UnlockButton_Click;
        // 
        // exitButton
        // 
        exitButton.AutoSize = true;
        exitButton.Location = new Point(463, 0);
        exitButton.Margin = new Padding(0);
        exitButton.Name = "exitButton";
        exitButton.Size = new Size(167, 90);
        exitButton.TabIndex = 1;
        exitButton.Text = "Exit";
        exitButton.UseVisualStyleBackColor = true;
        exitButton.Click += ExitButton_Click;
        // 
        // LockDialog
        // 
        AutoScaleDimensions = new SizeF(13F, 32F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(885, 532);
        ControlBox = false;
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        Margin = new Padding(6, 6, 6, 6);
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "LockDialog";
        Padding = new Padding(30, 34, 30, 34);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Locked";
        TopMost = true;
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        formTableLayoutPanel.ResumeLayout(false);
        formTableLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        buttonFlowLayoutPanel.PerformLayout();
        ResumeLayout(false);
    }
}
