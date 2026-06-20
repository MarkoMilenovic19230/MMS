namespace MmsImage.Client;

partial class Form1
{
    private System.ComponentModel.IContainer components = null;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null)) components.Dispose();
        base.Dispose(disposing);
    }

    #region Windows Form Designer generated code

    private void InitializeComponent()
    {
        toolbar = new FlowLayoutPanel();
        loadButton = new Button();
        filterCombo = new ComboBox();
        parameterLabel = new Label();
        parameterInput = new NumericUpDown();
        addFilterButton = new Button();
        applyButton = new Button();
        undoButton = new Button();
        redoButton = new Button();
        exportButton = new Button();
        zoomLabel = new Label();
        zoomInput = new TrackBar();
        batchPanel = new Panel();
        batchLabel = new Label();
        batchList = new ListBox();
        removeFilterButton = new Button();
        clearBatchButton = new Button();
        statusLabel = new Label();
        originalPanel = new Panel();
        originalPictureBox = new PictureBox();
        panel1 = new Panel();
        resultPictureBox = new PictureBox();

        toolbar.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)parameterInput).BeginInit();
        ((System.ComponentModel.ISupportInitialize)zoomInput).BeginInit();
        originalPanel.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)originalPictureBox).BeginInit();
        panel1.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)resultPictureBox).BeginInit();
        batchPanel.SuspendLayout();
        SuspendLayout();

        // toolbar
        toolbar.Controls.Add(loadButton);
        toolbar.Controls.Add(filterCombo);
        toolbar.Controls.Add(parameterLabel);
        toolbar.Controls.Add(parameterInput);
        toolbar.Controls.Add(addFilterButton);
        toolbar.Controls.Add(applyButton);
        toolbar.Controls.Add(undoButton);
        toolbar.Controls.Add(redoButton);
        toolbar.Controls.Add(exportButton);
        toolbar.Controls.Add(zoomLabel);
        toolbar.Controls.Add(zoomInput);
        toolbar.Dock = DockStyle.Top;
        toolbar.Location = new Point(0, 0);
        toolbar.Name = "toolbar";
        toolbar.Padding = new Padding(8, 7, 8, 4);
        toolbar.Size = new Size(1353, 40);
        toolbar.TabIndex = 2;

        // loadButton
        loadButton.Location = new Point(11, 10);
        loadButton.Name = "loadButton";
        loadButton.Size = new Size(72, 23);
        loadButton.TabIndex = 0;
        loadButton.Text = "Load";
        loadButton.Click += loadButton_Click;

        // filterCombo
        filterCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        filterCombo.Location = new Point(89, 10);
        filterCombo.Name = "filterCombo";
        filterCombo.Size = new Size(180, 23);
        filterCombo.TabIndex = 1;
        filterCombo.SelectedIndexChanged += filterCombo_SelectedIndexChanged;

        // parameterLabel
        parameterLabel.AutoSize = true;
        parameterLabel.Location = new Point(275, 7);
        parameterLabel.Name = "parameterLabel";
        parameterLabel.Padding = new Padding(8, 6, 0, 0);
        parameterLabel.Size = new Size(49, 21);
        parameterLabel.TabIndex = 2;
        parameterLabel.Text = "Param";

        // parameterInput
        parameterInput.Location = new Point(330, 10);
        parameterInput.Maximum = new decimal(new int[] { 255, 0, 0, 0 });
        parameterInput.Minimum = new decimal(new int[] { 255, 0, 0, int.MinValue });
        parameterInput.Name = "parameterInput";
        parameterInput.Size = new Size(72, 23);
        parameterInput.TabIndex = 3;
        parameterInput.Value = new decimal(new int[] { 25, 0, 0, 0 });

        // addFilterButton
        addFilterButton.Location = new Point(408, 10);
        addFilterButton.Name = "addFilterButton";
        addFilterButton.Size = new Size(80, 23);
        addFilterButton.TabIndex = 4;
        addFilterButton.Text = "+ Add";
        addFilterButton.Click += addFilterButton_Click;

        // applyButton
        applyButton.Location = new Point(494, 10);
        applyButton.Name = "applyButton";
        applyButton.Size = new Size(80, 23);
        applyButton.TabIndex = 5;
        applyButton.Text = "▶ Apply All";
        applyButton.Click += applyButton_Click;

        // undoButton
        undoButton.Location = new Point(580, 10);
        undoButton.Name = "undoButton";
        undoButton.Size = new Size(72, 23);
        undoButton.TabIndex = 6;
        undoButton.Text = "◀ Undo";
        undoButton.Click += undoButton_Click;

        // redoButton
        redoButton.Location = new Point(658, 10);
        redoButton.Name = "redoButton";
        redoButton.Size = new Size(72, 23);
        redoButton.TabIndex = 7;
        redoButton.Text = "Redo ▶";
        redoButton.Click += redoButton_Click;

        // exportButton
        exportButton.Location = new Point(736, 10);
        exportButton.Name = "exportButton";
        exportButton.Size = new Size(72, 23);
        exportButton.TabIndex = 8;
        exportButton.Text = "Export";
        exportButton.Click += exportButton_Click;

        // zoomLabel
        zoomLabel.AutoSize = true;
        zoomLabel.Location = new Point(814, 7);
        zoomLabel.Name = "zoomLabel";
        zoomLabel.Padding = new Padding(8, 6, 0, 0);
        zoomLabel.Size = new Size(47, 21);
        zoomLabel.TabIndex = 9;
        zoomLabel.Text = "Zoom";

        // zoomInput
        zoomInput.Location = new Point(867, 10);
        zoomInput.Maximum = 300;
        zoomInput.Minimum = 25;
        zoomInput.Name = "zoomInput";
        zoomInput.Size = new Size(89, 45);
        zoomInput.TabIndex = 10;
        zoomInput.TickFrequency = 25;
        zoomInput.Value = 100;
        zoomInput.ValueChanged += zoomInput_ValueChanged;

        // batchPanel (left side, below toolbar)
        batchPanel.Controls.Add(batchLabel);
        batchPanel.Controls.Add(batchList);
        batchPanel.Controls.Add(removeFilterButton);
        batchPanel.Controls.Add(clearBatchButton);
        batchPanel.Location = new Point(0, 43);
        batchPanel.Name = "batchPanel";
        batchPanel.Size = new Size(200, 478);
        batchPanel.TabIndex = 10;
        batchPanel.BorderStyle = BorderStyle.FixedSingle;

        // batchLabel
        batchLabel.Dock = DockStyle.Top;
        batchLabel.Text = "Filter Queue";
        batchLabel.Font = new Font(batchLabel.Font, FontStyle.Bold);
        batchLabel.Height = 22;
        batchLabel.Padding = new Padding(4, 4, 0, 0);

        // batchList
        batchList.Location = new Point(0, 22);
        batchList.Name = "batchList";
        batchList.Size = new Size(198, 408);
        batchList.TabIndex = 0;

        // removeFilterButton
        removeFilterButton.Location = new Point(0, 432);
        removeFilterButton.Name = "removeFilterButton";
        removeFilterButton.Size = new Size(98, 23);
        removeFilterButton.Text = "Remove";
        removeFilterButton.Click += removeFilterButton_Click;

        // clearBatchButton
        clearBatchButton.Location = new Point(100, 432);
        clearBatchButton.Name = "clearBatchButton";
        clearBatchButton.Size = new Size(98, 23);
        clearBatchButton.Text = "Clear All";
        clearBatchButton.Click += clearBatchButton_Click;

        // statusLabel
        statusLabel.Dock = DockStyle.Bottom;
        statusLabel.Location = new Point(0, 493);
        statusLabel.Name = "statusLabel";
        statusLabel.Padding = new Padding(8, 6, 8, 0);
        statusLabel.Size = new Size(1353, 28);
        statusLabel.TabIndex = 1;
        statusLabel.Text = "Ready";

        // originalPanel
        originalPanel.AutoScroll = true;
        originalPanel.Controls.Add(originalPictureBox);
        originalPanel.Location = new Point(202, 43);
        originalPanel.Name = "originalPanel";
        originalPanel.Size = new Size(570, 450);
        originalPanel.TabIndex = 4;

        // originalPictureBox
        originalPictureBox.Location = new Point(0, 0);
        originalPictureBox.Name = "originalPictureBox";
        originalPictureBox.Size = new Size(570, 450);
        originalPictureBox.SizeMode = PictureBoxSizeMode.StretchImage;
        originalPictureBox.TabIndex = 0;
        originalPictureBox.TabStop = false;
        originalPictureBox.MouseDown += pictureBox_MouseDown;
        originalPictureBox.MouseMove += pictureBox_MouseMove;
        originalPictureBox.MouseUp += pictureBox_MouseUp;

        // panel1 (result)
        panel1.AutoScroll = true;
        panel1.Controls.Add(resultPictureBox);
        panel1.Location = new Point(778, 43);
        panel1.Name = "panel1";
        panel1.Size = new Size(570, 450);
        panel1.TabIndex = 5;

        // resultPictureBox
        resultPictureBox.Location = new Point(0, 0);
        resultPictureBox.Name = "resultPictureBox";
        resultPictureBox.Size = new Size(570, 450);
        resultPictureBox.SizeMode = PictureBoxSizeMode.StretchImage;
        resultPictureBox.TabIndex = 3;
        resultPictureBox.TabStop = false;
        resultPictureBox.MouseDown += pictureBox_MouseDown;
        resultPictureBox.MouseMove += pictureBox_MouseMove;
        resultPictureBox.MouseUp += pictureBox_MouseUp;

        // Form1
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1353, 521);
        Controls.Add(panel1);
        Controls.Add(originalPanel);
        Controls.Add(batchPanel);
        Controls.Add(statusLabel);
        Controls.Add(toolbar);
        MinimumSize = new Size(1000, 580);
        Name = "Form1";
        Text = "MMS Image Client";
        Load += Form1_Load;

        toolbar.ResumeLayout(false);
        toolbar.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)parameterInput).EndInit();
        ((System.ComponentModel.ISupportInitialize)zoomInput).EndInit();
        originalPanel.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)originalPictureBox).EndInit();
        panel1.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)resultPictureBox).EndInit();
        batchPanel.ResumeLayout(false);
        ResumeLayout(false);
    }

    #endregion

    private FlowLayoutPanel toolbar;
    private Button loadButton;
    private ComboBox filterCombo;
    private Label parameterLabel;
    private NumericUpDown parameterInput;
    private Button addFilterButton;
    private Button applyButton;
    private Button undoButton;
    private Button redoButton;
    private Button exportButton;
    private Label zoomLabel;
    private TrackBar zoomInput;
    private Panel batchPanel;
    private Label batchLabel;
    private ListBox batchList;
    private Button removeFilterButton;
    private Button clearBatchButton;
    private Label statusLabel;
    private PictureBox resultPictureBox;
    private Panel originalPanel;
    private PictureBox originalPictureBox;
    private Panel panel1;
}
