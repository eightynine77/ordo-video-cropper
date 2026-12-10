using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Forms;
using testProgramCsharp;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;

namespace ordo_video_cropper
{
    public partial class Form1 : Form
    {
        private VideoCropControl videoCropControl;
        private Process _ffmpegProcess;          
        private int _lastReportedPercent = -1;

        public Form1()
        {
            InitializeComponent();
            comboBox1.SelectedIndex = 0;
            comboBox1.SelectedIndexChanged += comboBox1_SelectedIndexChanged;
            this.FormClosing += Form1_FormClosing;

            // Initialize and place the custom control in the empty space
            videoCropControl = new VideoCropControl();

            // Position it above label3 (Y = 254) in panel1
            videoCropControl.Location = new Point(0, 0);
            videoCropControl.Size = new Size(panel1.Width, label3.Top - 10);
            videoCropControl.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;

            panel1.Controls.Add(videoCropControl);

            // Wire up the final crop button event
            button1.Click += button1_Click;
        }

        private void comboBox1_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (videoCropControl != null)
            {
                videoCropControl.IsLockedRatio = comboBox1.SelectedItem != null
                    && comboBox1.SelectedItem.ToString() == "locked";
            }
        }

        private void Form1_Load(object sender, System.EventArgs e)
        {

        }

        private void selectFolderBtn_Click(object sender, System.EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(videoTextbox.Text) || !File.Exists(videoTextbox.Text))
            {
                MessageBox.Show("Please select a video file first.", "ERROR", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string folder = FolderPicker.PickFolder("select sestination folder");
            if (folder != null)
            {
                string fileName = Path.GetFileName(videoTextbox.Text);
                outputFolderTextbox.Text = Path.Combine(folder, fileName);
            }
        }

        private void LoadVideoIntoPlayer()
        {
            if (File.Exists(videoTextbox.Text))
            {
                videoCropControl.LoadVideo(videoTextbox.Text);
                statusTextbox.AppendText($"[{DateTime.Now:HH:mm:ss}] Video loaded successfully.\r\n");
            }
        }

        private void importVideoBtn_Click(object sender, System.EventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Title = "Select video file to compress";
            ofd.Filter = "mp4 video|*.mp4|mov video|*.mov|avi video|*.avi|mkv video|*.mkv|flv video|*.flv|wmv video|*.wmv|m4v video|*.m4v|All Files|*.*";
            if (ofd.ShowDialog() == DialogResult.OK)
            {
                videoTextbox.Text = ofd.FileName;
                LoadVideoIntoPlayer();
            }
        }


        private void videoTextbox_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);

                if (files.Length == 1 && File.Exists(files[0]))
                {
                    e.Effect = DragDropEffects.Copy;
                    return;
                }
            }

            e.Effect = DragDropEffects.None;
        }

        private void videoTextbox_DragDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);

            if (files.Length == 1 && File.Exists(files[0]))
            {
                videoTextbox.Text = files[0];
                LoadVideoIntoPlayer();
            }
        }

        private void outputFolderTextbox_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] paths = (string[])e.Data.GetData(DataFormats.FileDrop);

                if (paths.Length == 1 && Directory.Exists(paths[0]))
                {
                    e.Effect = DragDropEffects.Copy;
                    return;
                }
            }

            e.Effect = DragDropEffects.None;
        }

        private void outputFolderTextbox_DragDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            string[] paths = (string[])e.Data.GetData(DataFormats.FileDrop);

            if (paths.Length != 1 || !Directory.Exists(paths[0]))
                return;

            string inputFilePath = videoTextbox.Text;

            if (string.IsNullOrWhiteSpace(inputFilePath) || !File.Exists(inputFilePath))
            {
                MessageBox.Show(
                    "please drag-and-drop a video first.",
                    "ERROR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
                return;
            }

            string fileName = Path.GetFileName(inputFilePath);
            string combinedPath = Path.Combine(paths[0], fileName);

            outputFolderTextbox.Text = combinedPath;
        }

        private async void button1_Click(object sender, System.EventArgs e)
        {
            statusTextbox.Clear();

            if (!File.Exists(videoTextbox.Text) || string.IsNullOrWhiteSpace(outputFolderTextbox.Text))
            {
                MessageBox.Show("Please ensure input and output paths are valid.");
                return;
            }

            bool isLockedRatio = comboBox1.SelectedItem?.ToString() == "locked";
            videoCropControl.IsLockedRatio = isLockedRatio;

            Rectangle crop = videoCropControl.GetVideoCropRect();
            if (crop.IsEmpty || crop.Width == 0 || crop.Height == 0)
            {
                MessageBox.Show("Crop region is invalid.");
                return;
            }

            statusTextbox.AppendText($"[{DateTime.Now:HH:mm:ss}] Starting crop: {crop.Width}x{crop.Height}\r\n");
            button1.Enabled = false;
            _lastReportedPercent = -1; // Reset progress tracker

            string args = $"-y -i \"{videoTextbox.Text}\" -filter:v \"crop={crop.Width}:{crop.Height}:{crop.X}:{crop.Y}\" -c:a copy \"{outputFolderTextbox.Text}\"";

            try
            {
                // We await a TaskCompletionSource so the UI doesn't freeze, but we don't deadlock the stream.
                var tcs = new System.Threading.Tasks.TaskCompletionSource<bool>();

                _ffmpegProcess = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = Path.Combine(Application.StartupPath, "ffmpeg.exe"),
                        Arguments = args,
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardError = true // We read progress from here
                    },
                    EnableRaisingEvents = true
                };

                _ffmpegProcess.ErrorDataReceived += FfmpegProcess_ErrorDataReceived;

                // When FFmpeg exits, complete the Task so we can move on to the success notification
                _ffmpegProcess.Exited += (s, ev) =>
                {
                    tcs.TrySetResult(true);
                };

                _ffmpegProcess.Start();
                _ffmpegProcess.BeginErrorReadLine(); // MUST be called after Start()

                // Wait asynchronously for the Exited event to fire
                await tcs.Task;

                // Prevent updating UI if the user closed the window while running
                if (this.IsDisposed) return;

                statusTextbox.AppendText($"[{DateTime.Now:HH:mm:ss}] Cropping completed!\r\n");
                ShowCompletionNotification(outputFolderTextbox.Text);
            }
            catch (Exception ex)
            {
                statusTextbox.AppendText($"[{DateTime.Now:HH:mm:ss}] Error: {ex.Message}\r\n");
            }
            finally
            {
                button1.Enabled = true;
                _ffmpegProcess?.Dispose();
                _ffmpegProcess = null;
            }
        }

        private void FfmpegProcess_ErrorDataReceived(object sender, DataReceivedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;

            // Regex out the current time ffmpeg is processing (time=00:00:00.00)
            var timeMatch = Regex.Match(e.Data, @"time=(?<time>\d+:\d+:\d+\.\d+)");
            if (timeMatch.Success && TimeSpan.TryParse(timeMatch.Groups["time"].Value, out TimeSpan currentTime))
            {
                TimeSpan total = videoCropControl.VideoDuration;
                if (total.TotalSeconds > 0)
                {
                    double percent = (currentTime.TotalSeconds / total.TotalSeconds) * 100;
                    int currentPercent = (int)Math.Min(100, Math.Max(0, percent));

                    // Only output to the textbox every 5% so we don't clutter the UI
                    if (currentPercent >= _lastReportedPercent + 5 || currentPercent == 100)
                    {
                        _lastReportedPercent = currentPercent;

                        // Regex out the speed modifier to calculate Estimated Time of Arrival (ETA)
                        string timeLeftStr = "Calculating...";
                        var speedMatch = Regex.Match(e.Data, @"speed=\s*(?<speed>\d+(\.\d+)?)x");
                        if (speedMatch.Success && double.TryParse(speedMatch.Groups["speed"].Value, out double speed) && speed > 0)
                        {
                            double remainingSeconds = (total.TotalSeconds - currentTime.TotalSeconds) / speed;
                            timeLeftStr = TimeSpan.FromSeconds(Math.Max(0, remainingSeconds)).ToString(@"mm\:ss");
                        }

                        string progressMsg = $"[{DateTime.Now:HH:mm:ss}] Progress: {currentPercent}%  |  Est. Time Left: {timeLeftStr}\r\n";

                        // Push UI updates back to the main thread securely via the Form
                        if (!this.IsDisposed && this.IsHandleCreated)
                        {
                            this.BeginInvoke(new Action(() =>
                            {
                                if (!statusTextbox.IsDisposed)
                                    statusTextbox.AppendText(progressMsg);
                            }));
                        }
                    }
                }
            }
        }

        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            // Terminate the ghost process safely when the user exits the program
            if (_ffmpegProcess != null && !_ffmpegProcess.HasExited)
            {
                try { _ffmpegProcess.Kill(); }
                catch { /* Ignore exception if process just exited a millisecond ago */ }
            }
        }

        private void ShowCompletionNotification(string outputFilePath)
        {
            NotifyIcon notifyIcon = new NotifyIcon
            {
                Icon = SystemIcons.Information,
                Visible = true
            };

            notifyIcon.BalloonTipClicked += (s, ev) =>
            {
                // Open file explorer and highlight the new file
                if (File.Exists(outputFilePath))
                {
                    Process.Start("explorer.exe", $"/select,\"{outputFilePath}\"");
                }
                notifyIcon.Dispose();
            };

            notifyIcon.ShowBalloonTip(5000, "Cropping Finished", "Click here to view the video.", ToolTipIcon.Info);
        }

        private void videoTextbox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                LoadVideoIntoPlayer();
            }
        }

        private void outputFolderTextbox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                string fileName = Path.GetFileName(videoTextbox.Text);
                outputFolderTextbox.AppendText("\\" + fileName);
            }
        }
    }
}