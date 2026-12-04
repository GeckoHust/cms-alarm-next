namespace CmsAlarmNext.Server.Ui.Shell
{
    partial class MainForm
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            tabControl = new ReaLTaiizor.Controls.MaterialTabControl();
            navMenu = new CmsAlarmNext.Server.Ui.Controls.NavMenu();
            headerPanel = new Panel();
            headerRight = new FlowLayoutPanel();
            titleBarPanel = new FlowLayoutPanel();
            languageButton = new Button();
            loginButton = new Button();
            clockLabel = new Label();
            troubleLabel = new Label();
            headerLeft = new FlowLayoutPanel();
            demoBadgeLabel = new Label();
            siteLabel = new Label();
            siteCombo = CmsAlarmNext.Server.Ui.Controls.UiGrid.Combo(200);
            footerPanel = new Panel();
            footerHintLabel = new Label();
            hostStatusLabel = new Label();
            notifyIcon = new NotifyIcon(components);
            trayMenu = new ContextMenuStrip(components);
            trayShowItem = new ToolStripMenuItem();
            trayAboutItem = new ToolStripMenuItem();
            traySeparator = new ToolStripSeparator();
            trayExitItem = new ToolStripMenuItem();
            refreshTimer = new System.Windows.Forms.Timer(components);
            toolTip = new ToolTip(components);
            headerPanel.SuspendLayout();
            headerRight.SuspendLayout();
            titleBarPanel.SuspendLayout();
            headerLeft.SuspendLayout();
            footerPanel.SuspendLayout();
            trayMenu.SuspendLayout();
            SuspendLayout();
            //
            // tabControl
            //
            tabControl.Depth = 0;
            tabControl.Dock = DockStyle.Fill;
            tabControl.Location = new Point(233, 104);
            tabControl.MouseState = ReaLTaiizor.Helper.MaterialDrawHelper.MaterialMouseState.HOVER;
            tabControl.Multiline = true;
            tabControl.Name = "tabControl";
            tabControl.SelectedIndex = 0;
            tabControl.Size = new Size(1044, 668);
            tabControl.TabIndex = 0;
            tabControl.SelectedIndexChanged += TabControl_SelectedIndexChanged;
            //
            // navMenu — menu trái tự vẽ có tiêu đề nhóm (GD-05a, thay MaterialDrawer)
            //
            navMenu.Dock = DockStyle.Left;
            navMenu.Location = new Point(3, 104);
            navMenu.Name = "navMenu";
            navMenu.Size = new Size(230, 668);
            navMenu.TabIndex = 1;
            navMenu.TabStop = false;
            //
            // headerPanel
            //
            headerPanel.BackColor = Color.FromArgb(38, 50, 56);
            headerPanel.Controls.Add(headerRight);
            headerPanel.Controls.Add(headerLeft);
            headerPanel.Dock = DockStyle.Top;
            headerPanel.Location = new Point(3, 64);
            headerPanel.Name = "headerPanel";
            headerPanel.Padding = new Padding(6, 4, 6, 4);
            headerPanel.Size = new Size(1274, 40);
            headerPanel.TabIndex = 2;
            //
            // headerRight
            //
            headerRight.AutoSize = true;
            headerRight.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            headerRight.Controls.Add(clockLabel);
            headerRight.Controls.Add(troubleLabel);
            headerRight.Dock = DockStyle.Right;
            headerRight.FlowDirection = FlowDirection.RightToLeft;
            headerRight.Location = new Point(1000, 4);
            headerRight.Name = "headerRight";
            headerRight.Size = new Size(268, 32);
            headerRight.TabIndex = 1;
            headerRight.WrapContents = false;
            //
            // titleBarPanel — trên thanh tiêu đề MaterialForm (như VMS), không Dock; vị trí đặt lại trong PlaceTitleBarPanel
            //
            titleBarPanel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            titleBarPanel.AutoSize = true;
            titleBarPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            titleBarPanel.BackColor = Color.FromArgb(55, 71, 79);
            titleBarPanel.Controls.Add(languageButton);
            titleBarPanel.Controls.Add(loginButton);
            titleBarPanel.FlowDirection = FlowDirection.RightToLeft;
            titleBarPanel.Location = new Point(840, 28);
            titleBarPanel.Margin = new Padding(0);
            titleBarPanel.Name = "titleBarPanel";
            titleBarPanel.Size = new Size(430, 32);
            titleBarPanel.TabIndex = 4;
            titleBarPanel.WrapContents = false;
            //
            // languageButton
            //
            languageButton.AutoSize = true;
            languageButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            languageButton.BackColor = Color.FromArgb(55, 71, 79);
            languageButton.Cursor = Cursors.Hand;
            languageButton.FlatAppearance.BorderSize = 0;
            languageButton.FlatStyle = FlatStyle.Flat;
            languageButton.Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point, 0);
            languageButton.ForeColor = Color.FromArgb(236, 239, 241);
            languageButton.Margin = new Padding(4, 0, 0, 0);
            languageButton.Name = "languageButton";
            languageButton.Padding = new Padding(4, 2, 4, 2);
            languageButton.TabIndex = 0;
            languageButton.TabStop = false;
            languageButton.Text = "Tiếng Việt";
            languageButton.UseVisualStyleBackColor = false;
            languageButton.Click += LanguageButton_Click;
            //
            // loginButton
            //
            loginButton.AutoSize = true;
            loginButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            loginButton.BackColor = Color.FromArgb(55, 71, 79);
            loginButton.Cursor = Cursors.Hand;
            loginButton.FlatAppearance.BorderSize = 0;
            loginButton.FlatStyle = FlatStyle.Flat;
            loginButton.Font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point, 0);
            loginButton.ForeColor = Color.FromArgb(255, 167, 38);
            loginButton.Margin = new Padding(4, 0, 0, 0);
            loginButton.Name = "loginButton";
            loginButton.Padding = new Padding(4, 2, 4, 2);
            loginButton.TabIndex = 1;
            loginButton.TabStop = false;
            loginButton.Text = "Chưa đăng nhập - Bấm để đăng nhập";
            loginButton.UseVisualStyleBackColor = false;
            loginButton.Click += LoginButton_Click;
            //
            // clockLabel
            //
            clockLabel.AutoSize = true;
            clockLabel.ForeColor = Color.FromArgb(176, 190, 197);
            clockLabel.Margin = new Padding(12, 7, 0, 0);
            clockLabel.Name = "clockLabel";
            clockLabel.TabIndex = 2;
            clockLabel.Text = "21-11-2026 14:24:05";
            //
            // troubleLabel
            //
            troubleLabel.AutoSize = true;
            troubleLabel.Cursor = Cursors.Hand;
            troubleLabel.ForeColor = Color.FromArgb(255, 167, 38);
            troubleLabel.Margin = new Padding(12, 7, 0, 0);
            troubleLabel.Name = "troubleLabel";
            troubleLabel.TabIndex = 3;
            troubleLabel.Text = "0 sự cố";
            troubleLabel.Click += TroubleLabel_Click;
            //
            // headerLeft
            //
            headerLeft.AutoSize = true;
            headerLeft.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            headerLeft.Controls.Add(demoBadgeLabel);
            headerLeft.Controls.Add(siteLabel);
            headerLeft.Controls.Add(siteCombo);
            headerLeft.Dock = DockStyle.Left;
            headerLeft.Location = new Point(6, 4);
            headerLeft.Name = "headerLeft";
            headerLeft.Size = new Size(420, 32);
            headerLeft.TabIndex = 0;
            headerLeft.WrapContents = false;
            //
            // demoBadgeLabel
            //
            demoBadgeLabel.AutoSize = true;
            demoBadgeLabel.BackColor = Color.FromArgb(255, 167, 38);
            demoBadgeLabel.ForeColor = Color.FromArgb(62, 39, 35);
            demoBadgeLabel.Margin = new Padding(0, 4, 12, 0);
            demoBadgeLabel.Name = "demoBadgeLabel";
            demoBadgeLabel.Padding = new Padding(8, 3, 8, 3);
            demoBadgeLabel.TabIndex = 0;
            demoBadgeLabel.Text = "Dữ liệu mẫu";
            //
            // siteLabel — ô chọn site đang làm việc (GD-05a, như ô chọn server của web admin VMS Pro)
            //
            siteLabel.AutoSize = true;
            siteLabel.ForeColor = Color.FromArgb(176, 190, 197);
            siteLabel.Margin = new Padding(0, 7, 6, 0);
            siteLabel.Name = "siteLabel";
            siteLabel.TabIndex = 1;
            siteLabel.Text = "Site";
            //
            // siteCombo
            //
            siteCombo.Margin = new Padding(0, 3, 12, 0);
            siteCombo.Name = "siteCombo";
            siteCombo.TabIndex = 2;
            siteCombo.TabStop = false;
            siteCombo.SelectionChangeCommitted += SiteCombo_SelectionChangeCommitted;
            //
            // footerPanel
            //
            footerPanel.BackColor = Color.FromArgb(38, 50, 56);
            footerPanel.Controls.Add(footerHintLabel);
            footerPanel.Controls.Add(hostStatusLabel);
            footerPanel.Dock = DockStyle.Bottom;
            footerPanel.Location = new Point(3, 772);
            footerPanel.Name = "footerPanel";
            footerPanel.Padding = new Padding(8, 4, 8, 4);
            footerPanel.Size = new Size(1274, 26);
            footerPanel.TabIndex = 3;
            //
            // footerHintLabel
            //
            footerHintLabel.AutoSize = true;
            footerHintLabel.Dock = DockStyle.Right;
            footerHintLabel.ForeColor = Color.FromArgb(176, 190, 197);
            footerHintLabel.Name = "footerHintLabel";
            footerHintLabel.TabIndex = 1;
            footerHintLabel.Text = "X = ẩn xuống khay";
            //
            // hostStatusLabel
            //
            hostStatusLabel.AutoSize = true;
            hostStatusLabel.Dock = DockStyle.Left;
            hostStatusLabel.ForeColor = Color.FromArgb(176, 190, 197);
            hostStatusLabel.Name = "hostStatusLabel";
            hostStatusLabel.TabIndex = 0;
            hostStatusLabel.Text = "● Server đang chạy";
            //
            // notifyIcon
            //
            notifyIcon.ContextMenuStrip = trayMenu;
            notifyIcon.Text = "CMS Alarm Next Server";
            notifyIcon.Visible = true;
            notifyIcon.MouseDoubleClick += NotifyIcon_MouseDoubleClick;
            //
            // trayMenu
            //
            trayMenu.Items.AddRange(new ToolStripItem[] { trayShowItem, trayAboutItem, traySeparator, trayExitItem });
            trayMenu.Name = "trayMenu";
            trayMenu.Size = new Size(140, 76);
            //
            // trayShowItem
            //
            trayShowItem.Name = "trayShowItem";
            trayShowItem.Size = new Size(139, 22);
            trayShowItem.Text = "Hiện";
            trayShowItem.Click += TrayShowItem_Click;
            //
            // trayAboutItem
            //
            trayAboutItem.Name = "trayAboutItem";
            trayAboutItem.Size = new Size(139, 22);
            trayAboutItem.Text = "Giới thiệu";
            trayAboutItem.Click += TrayAboutItem_Click;
            //
            // traySeparator
            //
            traySeparator.Name = "traySeparator";
            traySeparator.Size = new Size(136, 6);
            //
            // trayExitItem
            //
            trayExitItem.Name = "trayExitItem";
            trayExitItem.Size = new Size(139, 22);
            trayExitItem.Text = "Thoát";
            trayExitItem.Click += TrayExitItem_Click;
            //
            // refreshTimer
            //
            refreshTimer.Interval = 1000;
            refreshTimer.Tick += RefreshTimer_Tick;
            //
            // MainForm
            //
            AutoScaleDimensions = new SizeF(7F, 17F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1280, 800);
            Controls.Add(titleBarPanel);
            Controls.Add(tabControl);
            Controls.Add(navMenu);
            Controls.Add(headerPanel);
            Controls.Add(footerPanel);
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point, 0);
            ForeColor = Color.White;
            MinimumSize = new Size(1024, 680);
            Name = "MainForm";
            Padding = new Padding(3, 64, 3, 2);
            StartPosition = FormStartPosition.CenterScreen;
            Text = "CMS Alarm Next Server";
            headerPanel.ResumeLayout(false);
            headerPanel.PerformLayout();
            headerRight.ResumeLayout(false);
            headerRight.PerformLayout();
            titleBarPanel.ResumeLayout(false);
            titleBarPanel.PerformLayout();
            headerLeft.ResumeLayout(false);
            headerLeft.PerformLayout();
            footerPanel.ResumeLayout(false);
            footerPanel.PerformLayout();
            trayMenu.ResumeLayout(false);
            ResumeLayout(false);
        }

        #endregion

        private ReaLTaiizor.Controls.MaterialTabControl tabControl;
        private CmsAlarmNext.Server.Ui.Controls.NavMenu navMenu;
        private Panel headerPanel;
        private FlowLayoutPanel headerRight;
        private FlowLayoutPanel titleBarPanel;
        private Button languageButton;
        private Button loginButton;
        private Label clockLabel;
        private Label troubleLabel;
        private FlowLayoutPanel headerLeft;
        private Label demoBadgeLabel;
        private Label siteLabel;
        private ComboBox siteCombo;
        private Panel footerPanel;
        private Label footerHintLabel;
        private Label hostStatusLabel;
        private NotifyIcon notifyIcon;
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem trayShowItem;
        private ToolStripMenuItem trayAboutItem;
        private ToolStripSeparator traySeparator;
        private ToolStripMenuItem trayExitItem;
        private System.Windows.Forms.Timer refreshTimer;
        private ToolTip toolTip;
    }
}
