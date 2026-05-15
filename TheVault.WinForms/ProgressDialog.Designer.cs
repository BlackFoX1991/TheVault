namespace TheVault.WinForms;

partial class ProgressDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label messageLabel = null!;
    private Label waitLabel = null!;
    private ProgressBar progressBar = null!;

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
        ComponentResourceManager resources = new ComponentResourceManager(typeof(ProgressDialog));
        rootTableLayoutPanel = new TableLayoutPanel();
        messageLabel = new Label();
        progressBar = new ProgressBar();
        waitLabel = new Label();
        rootTableLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(messageLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(progressBar, 0, 1);
        rootTableLayoutPanel.Controls.Add(waitLabel, 0, 2);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 3;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(392, 89);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // messageLabel
        // 
        messageLabel.AutoSize = true;
        messageLabel.Dock = DockStyle.Fill;
        messageLabel.Location = new Point(0, 0);
        messageLabel.Margin = new Padding(0, 0, 0, 12);
        messageLabel.Name = "messageLabel";
        messageLabel.Size = new Size(392, 15);
        messageLabel.TabIndex = 0;
        messageLabel.Text = "Working...";
        // 
        // progressBar
        // 
        progressBar.Dock = DockStyle.Fill;
        progressBar.Location = new Point(0, 27);
        progressBar.Margin = new Padding(0);
        progressBar.MarqueeAnimationSpeed = 30;
        progressBar.Name = "progressBar";
        progressBar.Size = new Size(392, 20);
        progressBar.Style = ProgressBarStyle.Marquee;
        progressBar.TabIndex = 1;
        // 
        // waitLabel
        // 
        waitLabel.AutoSize = true;
        waitLabel.Dock = DockStyle.Fill;
        waitLabel.ForeColor = SystemColors.GrayText;
        waitLabel.Location = new Point(0, 57);
        waitLabel.Margin = new Padding(0, 10, 0, 0);
        waitLabel.Name = "waitLabel";
        waitLabel.Size = new Size(392, 32);
        waitLabel.TabIndex = 2;
        waitLabel.Text = "Please wait until the operation finishes.";
        // 
        // ProgressDialog
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(424, 121);
        ControlBox = false;
        Controls.Add(rootTableLayoutPanel);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        Icon = (Icon)resources.GetObject("$this.Icon");
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "ProgressDialog";
        Padding = new Padding(16);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Please Wait";
        Shown += ProgressDialog_Shown;
        rootTableLayoutPanel.ResumeLayout(false);
        rootTableLayoutPanel.PerformLayout();
        ResumeLayout(false);
    }
}
