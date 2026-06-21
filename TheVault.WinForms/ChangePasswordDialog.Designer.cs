namespace TheVault.WinForms;

partial class ChangePasswordDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label descriptionLabel = null!;
    private TableLayoutPanel formTableLayoutPanel = null!;
    private Label currentLabel = null!;
    private TextBox currentTextBox = null!;
    private Label newLabel = null!;
    private TextBox newTextBox = null!;
    private Label confirmLabel = null!;
    private TextBox confirmTextBox = null!;
    private CheckBox showPasswordsCheckBox = null!;
    private FlowLayoutPanel buttonFlowLayoutPanel = null!;
    private Button okButton = null!;
    private Button cancelButton = null!;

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
        descriptionLabel = new Label();
        formTableLayoutPanel = new TableLayoutPanel();
        currentLabel = new Label();
        currentTextBox = new TextBox();
        newLabel = new Label();
        newTextBox = new TextBox();
        confirmLabel = new Label();
        confirmTextBox = new TextBox();
        showPasswordsCheckBox = new CheckBox();
        buttonFlowLayoutPanel = new FlowLayoutPanel();
        okButton = new Button();
        cancelButton = new Button();
        rootTableLayoutPanel.SuspendLayout();
        formTableLayoutPanel.SuspendLayout();
        buttonFlowLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(descriptionLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(formTableLayoutPanel, 0, 1);
        rootTableLayoutPanel.Controls.Add(showPasswordsCheckBox, 0, 2);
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
        rootTableLayoutPanel.Size = new Size(869, 452);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // descriptionLabel
        // 
        descriptionLabel.AutoSize = true;
        descriptionLabel.Dock = DockStyle.Fill;
        descriptionLabel.Location = new Point(0, 0);
        descriptionLabel.Margin = new Padding(0, 0, 0, 26);
        descriptionLabel.Name = "descriptionLabel";
        descriptionLabel.Size = new Size(869, 32);
        descriptionLabel.TabIndex = 0;
        descriptionLabel.Text = "Enter the current password and choose a new one.";
        // 
        // formTableLayoutPanel
        // 
        formTableLayoutPanel.ColumnCount = 2;
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 279F));
        formTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        formTableLayoutPanel.Controls.Add(currentLabel, 0, 0);
        formTableLayoutPanel.Controls.Add(currentTextBox, 1, 0);
        formTableLayoutPanel.Controls.Add(newLabel, 0, 1);
        formTableLayoutPanel.Controls.Add(newTextBox, 1, 1);
        formTableLayoutPanel.Controls.Add(confirmLabel, 0, 2);
        formTableLayoutPanel.Controls.Add(confirmTextBox, 1, 2);
        formTableLayoutPanel.AutoSize = true;
        formTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        formTableLayoutPanel.Dock = DockStyle.Fill;
        formTableLayoutPanel.Location = new Point(0, 58);
        formTableLayoutPanel.Margin = new Padding(0, 0, 0, 17);
        formTableLayoutPanel.Name = "formTableLayoutPanel";
        formTableLayoutPanel.RowCount = 3;
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.RowStyles.Add(new RowStyle());
        formTableLayoutPanel.Size = new Size(869, 213);
        formTableLayoutPanel.TabIndex = 1;
        // 
        // currentLabel
        // 
        currentLabel.Anchor = AnchorStyles.Left;
        currentLabel.AutoSize = true;
        currentLabel.Location = new Point(0, 12);
        currentLabel.Margin = new Padding(0, 0, 22, 0);
        currentLabel.Name = "currentLabel";
        currentLabel.Size = new Size(200, 32);
        currentLabel.TabIndex = 0;
        currentLabel.Text = "Current password";
        // 
        // currentTextBox
        // 
        currentTextBox.Dock = DockStyle.Fill;
        currentTextBox.Location = new Point(279, 0);
        currentTextBox.Margin = new Padding(0, 0, 0, 17);
        currentTextBox.Name = "currentTextBox";
        currentTextBox.Size = new Size(590, 39);
        currentTextBox.TabIndex = 0;
        currentTextBox.UseSystemPasswordChar = true;
        // 
        // newLabel
        // 
        newLabel.Anchor = AnchorStyles.Left;
        newLabel.AutoSize = true;
        newLabel.Location = new Point(0, 68);
        newLabel.Margin = new Padding(0, 0, 22, 0);
        newLabel.Name = "newLabel";
        newLabel.Size = new Size(168, 32);
        newLabel.TabIndex = 1;
        newLabel.Text = "New password";
        // 
        // newTextBox
        // 
        newTextBox.Dock = DockStyle.Fill;
        newTextBox.Location = new Point(279, 56);
        newTextBox.Margin = new Padding(0, 0, 0, 17);
        newTextBox.Name = "newTextBox";
        newTextBox.Size = new Size(590, 39);
        newTextBox.TabIndex = 1;
        newTextBox.UseSystemPasswordChar = true;
        // 
        // confirmLabel
        // 
        confirmLabel.Anchor = AnchorStyles.Left;
        confirmLabel.AutoSize = true;
        confirmLabel.Location = new Point(0, 146);
        confirmLabel.Margin = new Padding(0, 0, 22, 0);
        confirmLabel.Name = "confirmLabel";
        confirmLabel.Size = new Size(257, 32);
        confirmLabel.TabIndex = 2;
        confirmLabel.Text = "Confirm new password";
        // 
        // confirmTextBox
        // 
        confirmTextBox.Dock = DockStyle.Fill;
        confirmTextBox.Location = new Point(279, 112);
        confirmTextBox.Margin = new Padding(0);
        confirmTextBox.Name = "confirmTextBox";
        confirmTextBox.Size = new Size(590, 39);
        confirmTextBox.TabIndex = 2;
        confirmTextBox.UseSystemPasswordChar = true;
        // 
        // showPasswordsCheckBox
        // 
        showPasswordsCheckBox.AutoSize = true;
        showPasswordsCheckBox.Location = new Point(0, 288);
        showPasswordsCheckBox.Margin = new Padding(0, 0, 0, 26);
        showPasswordsCheckBox.Name = "showPasswordsCheckBox";
        showPasswordsCheckBox.Size = new Size(220, 36);
        showPasswordsCheckBox.TabIndex = 2;
        showPasswordsCheckBox.Text = "Show passwords";
        showPasswordsCheckBox.UseVisualStyleBackColor = true;
        showPasswordsCheckBox.CheckedChanged += ShowPasswordsCheckBox_CheckedChanged;
        // 
        // buttonFlowLayoutPanel
        // 
        buttonFlowLayoutPanel.AutoSize = true;
        buttonFlowLayoutPanel.Controls.Add(okButton);
        buttonFlowLayoutPanel.Controls.Add(cancelButton);
        buttonFlowLayoutPanel.Dock = DockStyle.Fill;
        buttonFlowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
        buttonFlowLayoutPanel.Location = new Point(0, 350);
        buttonFlowLayoutPanel.Margin = new Padding(0);
        buttonFlowLayoutPanel.Name = "buttonFlowLayoutPanel";
        buttonFlowLayoutPanel.Size = new Size(869, 102);
        buttonFlowLayoutPanel.TabIndex = 3;
        // 
        // okButton
        // 
        okButton.AutoSize = true;
        okButton.Location = new Point(657, 0);
        okButton.Margin = new Padding(0, 0, 15, 0);
        okButton.Name = "okButton";
        okButton.Size = new Size(197, 90);
        okButton.TabIndex = 0;
        okButton.Text = "Change";
        okButton.UseVisualStyleBackColor = true;
        okButton.Click += OkButton_Click;
        // 
        // cancelButton
        // 
        cancelButton.AutoSize = true;
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new Point(481, 0);
        cancelButton.Margin = new Padding(0);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(176, 90);
        cancelButton.TabIndex = 1;
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        // 
        // ChangePasswordDialog
        // 
        AutoScaleDimensions = new SizeF(13F, 32F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(929, 520);
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
        Margin = new Padding(6, 6, 6, 6);
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(936, 489);
        Name = "ChangePasswordDialog";
        Padding = new Padding(30, 34, 30, 34);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Change Password";
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        formTableLayoutPanel.ResumeLayout(false);
        formTableLayoutPanel.PerformLayout();
        buttonFlowLayoutPanel.ResumeLayout(false);
        buttonFlowLayoutPanel.PerformLayout();
        ResumeLayout(false);
    }
}
