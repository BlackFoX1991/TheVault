namespace TheVault.WinForms;

partial class ProgressDialog
{
    private IContainer components = null!;
    private TableLayoutPanel rootTableLayoutPanel = null!;
    private Label messageLabel = null!;
    private ProgressBar progressBar = null!;
    private Label progressSummaryLabel = null!;
    private TableLayoutPanel detailsTableLayoutPanel = null!;
    private Label statusCaptionLabel = null!;
    private Label statusValueLabel = null!;
    private Label currentItemCaptionLabel = null!;
    private Label currentItemValueLabel = null!;
    private Label elapsedCaptionLabel = null!;
    private Label elapsedValueLabel = null!;
    private Label remainingCaptionLabel = null!;
    private Label remainingValueLabel = null!;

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
        progressSummaryLabel = new Label();
        detailsTableLayoutPanel = new TableLayoutPanel();
        statusCaptionLabel = new Label();
        statusValueLabel = new Label();
        currentItemCaptionLabel = new Label();
        currentItemValueLabel = new Label();
        elapsedCaptionLabel = new Label();
        elapsedValueLabel = new Label();
        remainingCaptionLabel = new Label();
        remainingValueLabel = new Label();
        rootTableLayoutPanel.SuspendLayout();
        detailsTableLayoutPanel.SuspendLayout();
        SuspendLayout();
        // 
        // rootTableLayoutPanel
        // 
        rootTableLayoutPanel.ColumnCount = 1;
        rootTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootTableLayoutPanel.Controls.Add(messageLabel, 0, 0);
        rootTableLayoutPanel.Controls.Add(progressBar, 0, 1);
        rootTableLayoutPanel.Controls.Add(progressSummaryLabel, 0, 2);
        rootTableLayoutPanel.Controls.Add(detailsTableLayoutPanel, 0, 3);
        rootTableLayoutPanel.Dock = DockStyle.Fill;
        rootTableLayoutPanel.Location = new Point(16, 16);
        rootTableLayoutPanel.Margin = new Padding(0);
        rootTableLayoutPanel.Name = "rootTableLayoutPanel";
        rootTableLayoutPanel.RowCount = 4;
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.RowStyles.Add(new RowStyle());
        rootTableLayoutPanel.Size = new Size(448, 160);
        rootTableLayoutPanel.TabIndex = 0;
        // 
        // messageLabel
        // 
        messageLabel.AutoSize = true;
        messageLabel.Dock = DockStyle.Fill;
        messageLabel.Location = new Point(0, 0);
        messageLabel.Margin = new Padding(0, 0, 0, 12);
        messageLabel.Name = "messageLabel";
        messageLabel.Size = new Size(448, 15);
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
        progressBar.Size = new Size(448, 20);
        progressBar.Style = ProgressBarStyle.Marquee;
        progressBar.TabIndex = 1;
        // 
        // progressSummaryLabel
        // 
        progressSummaryLabel.AutoSize = true;
        progressSummaryLabel.Dock = DockStyle.Fill;
        progressSummaryLabel.ForeColor = SystemColors.GrayText;
        progressSummaryLabel.Location = new Point(0, 57);
        progressSummaryLabel.Margin = new Padding(0, 10, 0, 0);
        progressSummaryLabel.Name = "progressSummaryLabel";
        progressSummaryLabel.Size = new Size(448, 15);
        progressSummaryLabel.TabIndex = 2;
        progressSummaryLabel.Text = "Calculating progress...";
        // 
        // detailsTableLayoutPanel
        // 
        detailsTableLayoutPanel.AutoSize = true;
        detailsTableLayoutPanel.ColumnCount = 2;
        detailsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
        detailsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        detailsTableLayoutPanel.Controls.Add(statusCaptionLabel, 0, 0);
        detailsTableLayoutPanel.Controls.Add(statusValueLabel, 1, 0);
        detailsTableLayoutPanel.Controls.Add(currentItemCaptionLabel, 0, 1);
        detailsTableLayoutPanel.Controls.Add(currentItemValueLabel, 1, 1);
        detailsTableLayoutPanel.Controls.Add(elapsedCaptionLabel, 0, 2);
        detailsTableLayoutPanel.Controls.Add(elapsedValueLabel, 1, 2);
        detailsTableLayoutPanel.Controls.Add(remainingCaptionLabel, 0, 3);
        detailsTableLayoutPanel.Controls.Add(remainingValueLabel, 1, 3);
        detailsTableLayoutPanel.Dock = DockStyle.Fill;
        detailsTableLayoutPanel.Location = new Point(0, 84);
        detailsTableLayoutPanel.Margin = new Padding(0, 12, 0, 0);
        detailsTableLayoutPanel.Name = "detailsTableLayoutPanel";
        detailsTableLayoutPanel.RowCount = 4;
        detailsTableLayoutPanel.RowStyles.Add(new RowStyle());
        detailsTableLayoutPanel.RowStyles.Add(new RowStyle());
        detailsTableLayoutPanel.RowStyles.Add(new RowStyle());
        detailsTableLayoutPanel.RowStyles.Add(new RowStyle());
        detailsTableLayoutPanel.Size = new Size(448, 78);
        detailsTableLayoutPanel.TabIndex = 3;
        // 
        // statusCaptionLabel
        // 
        statusCaptionLabel.AutoSize = true;
        statusCaptionLabel.ForeColor = SystemColors.GrayText;
        statusCaptionLabel.Location = new Point(0, 0);
        statusCaptionLabel.Margin = new Padding(0, 0, 12, 6);
        statusCaptionLabel.Name = "statusCaptionLabel";
        statusCaptionLabel.Size = new Size(39, 15);
        statusCaptionLabel.TabIndex = 0;
        statusCaptionLabel.Text = "Status";
        // 
        // statusValueLabel
        // 
        statusValueLabel.AutoSize = true;
        statusValueLabel.Dock = DockStyle.Fill;
        statusValueLabel.Location = new Point(86, 0);
        statusValueLabel.Margin = new Padding(0, 0, 0, 6);
        statusValueLabel.Name = "statusValueLabel";
        statusValueLabel.Size = new Size(362, 15);
        statusValueLabel.TabIndex = 1;
        statusValueLabel.Text = "Waiting to start...";
        // 
        // currentItemCaptionLabel
        // 
        currentItemCaptionLabel.AutoSize = true;
        currentItemCaptionLabel.ForeColor = SystemColors.GrayText;
        currentItemCaptionLabel.Location = new Point(0, 21);
        currentItemCaptionLabel.Margin = new Padding(0, 0, 12, 6);
        currentItemCaptionLabel.Name = "currentItemCaptionLabel";
        currentItemCaptionLabel.Size = new Size(74, 15);
        currentItemCaptionLabel.TabIndex = 2;
        currentItemCaptionLabel.Text = "Current item";
        // 
        // currentItemValueLabel
        // 
        currentItemValueLabel.AutoSize = true;
        currentItemValueLabel.Dock = DockStyle.Fill;
        currentItemValueLabel.Location = new Point(86, 21);
        currentItemValueLabel.Margin = new Padding(0, 0, 0, 6);
        currentItemValueLabel.MaximumSize = new Size(397, 0);
        currentItemValueLabel.Name = "currentItemValueLabel";
        currentItemValueLabel.Size = new Size(362, 15);
        currentItemValueLabel.TabIndex = 3;
        currentItemValueLabel.Text = "Waiting to start...";
        // 
        // elapsedCaptionLabel
        // 
        elapsedCaptionLabel.AutoSize = true;
        elapsedCaptionLabel.ForeColor = SystemColors.GrayText;
        elapsedCaptionLabel.Location = new Point(0, 42);
        elapsedCaptionLabel.Margin = new Padding(0, 0, 12, 6);
        elapsedCaptionLabel.Name = "elapsedCaptionLabel";
        elapsedCaptionLabel.Size = new Size(47, 15);
        elapsedCaptionLabel.TabIndex = 4;
        elapsedCaptionLabel.Text = "Elapsed";
        // 
        // elapsedValueLabel
        // 
        elapsedValueLabel.AutoSize = true;
        elapsedValueLabel.Dock = DockStyle.Fill;
        elapsedValueLabel.Location = new Point(86, 42);
        elapsedValueLabel.Margin = new Padding(0, 0, 0, 6);
        elapsedValueLabel.Name = "elapsedValueLabel";
        elapsedValueLabel.Size = new Size(362, 15);
        elapsedValueLabel.TabIndex = 5;
        elapsedValueLabel.Text = "00:00:00";
        // 
        // remainingCaptionLabel
        // 
        remainingCaptionLabel.AutoSize = true;
        remainingCaptionLabel.ForeColor = SystemColors.GrayText;
        remainingCaptionLabel.Location = new Point(0, 63);
        remainingCaptionLabel.Margin = new Padding(0, 0, 12, 0);
        remainingCaptionLabel.Name = "remainingCaptionLabel";
        remainingCaptionLabel.Size = new Size(64, 15);
        remainingCaptionLabel.TabIndex = 6;
        remainingCaptionLabel.Text = "Remaining";
        // 
        // remainingValueLabel
        // 
        remainingValueLabel.AutoSize = true;
        remainingValueLabel.Dock = DockStyle.Fill;
        remainingValueLabel.Location = new Point(86, 63);
        remainingValueLabel.Margin = new Padding(0);
        remainingValueLabel.Name = "remainingValueLabel";
        remainingValueLabel.Size = new Size(362, 15);
        remainingValueLabel.TabIndex = 7;
        remainingValueLabel.Text = "Calculating...";
        // 
        // ProgressDialog
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        // Sized with headroom so the four detail rows (Status/Current item/Elapsed/Remaining) all fit;
        // the previous 192px client clipped the bottom rows (the content needs ~266px including padding).
        ClientSize = new Size(480, 280);
        ControlBox = false;
        Controls.Add(rootTableLayoutPanel);
        DoubleBuffered = true;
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
        detailsTableLayoutPanel.ResumeLayout(false);
        detailsTableLayoutPanel.PerformLayout();
        ResumeLayout(false);
    }
}
