using System;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows;
using System.Windows.Threading;
using System.Collections.Generic;

namespace ordo_video_cropper
{
    public class VideoCropControl : System.Windows.Forms.UserControl
    {
        private ElementHost _host;
        private Grid _rootGrid;
        private MediaElement _mediaPlayer;
        private Canvas _cropCanvas;

        // UI Elements for Crop Tool
        private System.Windows.Shapes.Rectangle _cropRect;
        private List<System.Windows.Shapes.Rectangle> _handles;
        private Grid _playerBar;
        private System.Windows.Controls.Button _playPauseBtn;
        private Slider _timelineSlider;
        private Slider _volumeSlider;

        private DispatcherTimer _hideTimer;
        private DispatcherTimer _timelineTimer;

        private bool _isPlaying = false;
        public bool IsLockedRatio { get; set; } = false;
        public TimeSpan VideoDuration { get; private set; } = TimeSpan.Zero;

        // Interaction State
        private enum HitType { None, Move, TL, TR, BL, BR, L, R, T, B };
        private HitType _currentHit = HitType.None;
        private System.Windows.Point _lastMousePos;
        private double _originalRatio = 1.0;
        private const double HANDLE_SIZE = 10;

        public VideoCropControl()
        {
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            _host = new ElementHost { Dock = DockStyle.Fill };
            _rootGrid = new Grid { Background = System.Windows.Media.Brushes.Black };

            _mediaPlayer = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Manual,
                Stretch = Stretch.Uniform
            };
            _mediaPlayer.MediaOpened += MediaPlayer_MediaOpened;
            _mediaPlayer.MediaEnded += (s, e) => { _mediaPlayer.Position = TimeSpan.Zero; Pause(); };
            _rootGrid.Children.Add(_mediaPlayer);

            _cropCanvas = new Canvas { Background = System.Windows.Media.Brushes.Transparent };
            _cropCanvas.MouseMove += CropCanvas_MouseMove;
            _cropCanvas.MouseLeftButtonDown += CropCanvas_MouseLeftButtonDown;
            _cropCanvas.MouseLeftButtonUp += CropCanvas_MouseLeftButtonUp;
            _cropCanvas.SizeChanged += (s, e) => ClampCropRectToBounds();
            _rootGrid.Children.Add(_cropCanvas);

            // Crop Rectangle
            _cropRect = new System.Windows.Shapes.Rectangle
            {
                Stroke = System.Windows.Media.Brushes.Red,
                StrokeThickness = 2,
                Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 255, 0, 0)),
                Visibility = Visibility.Hidden
            };
            _cropCanvas.Children.Add(_cropRect);

            // Create 8 handles
            _handles = new List<System.Windows.Shapes.Rectangle>();
            for (int i = 0; i < 8; i++)
            {
                var handle = new System.Windows.Shapes.Rectangle
                {
                    Width = HANDLE_SIZE,
                    Height = HANDLE_SIZE,
                    Fill = System.Windows.Media.Brushes.Black,
                    Stroke = System.Windows.Media.Brushes.White,
                    StrokeThickness = 1,
                    Visibility = Visibility.Hidden
                };
                _handles.Add(handle);
                _cropCanvas.Children.Add(handle);
            }

            // Player Bar Setup
            _playerBar = new Grid
            {
                Height = 40,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, 20, 20, 20))
            };
            _playerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            _playerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _playerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });

            _playPauseBtn = new System.Windows.Controls.Button { Content = "▶", Margin = new Thickness(5) };
            _playPauseBtn.Click += (s, e) => TogglePlayPause();
            Grid.SetColumn(_playPauseBtn, 0);
            _playerBar.Children.Add(_playPauseBtn);

            _timelineSlider = new Slider { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
            _timelineSlider.PreviewMouseLeftButtonUp += (s, e) => _mediaPlayer.Position = TimeSpan.FromSeconds(_timelineSlider.Value);
            Grid.SetColumn(_timelineSlider, 1);
            _playerBar.Children.Add(_timelineSlider);

            _volumeSlider = new Slider { Minimum = 0, Maximum = 1, Value = 0.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5) };
            _volumeSlider.ValueChanged += (s, e) => _mediaPlayer.Volume = _volumeSlider.Value;
            Grid.SetColumn(_volumeSlider, 2);
            _playerBar.Children.Add(_volumeSlider);

            _playerBar.MouseMove += (s, e) => { _hideTimer.Stop(); _hideTimer.Start(); };

            _rootGrid.Children.Add(_playerBar);
            _host.Child = _rootGrid;
            this.Controls.Add(_host);

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _hideTimer.Tick += (s, e) => { _playerBar.Visibility = Visibility.Hidden; _hideTimer.Stop(); };

            _timelineTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _timelineTimer.Tick += (s, e) =>
            {
                if (_mediaPlayer.NaturalDuration.HasTimeSpan && !_timelineSlider.IsMouseOver)
                    _timelineSlider.Value = _mediaPlayer.Position.TotalSeconds;
            };
            _timelineTimer.Start();
        }

        public void LoadVideo(string filePath)
        {
            _mediaPlayer.Source = new Uri(filePath);
            Play();
        }

        private void MediaPlayer_MediaOpened(object sender, RoutedEventArgs e)
        {
            if (_mediaPlayer.NaturalDuration.HasTimeSpan)
            {
                _timelineSlider.Maximum = _mediaPlayer.NaturalDuration.TimeSpan.TotalSeconds;
                VideoDuration = _mediaPlayer.NaturalDuration.TimeSpan; 
            }

            if (_mediaPlayer.NaturalVideoHeight > 0)
                _originalRatio = (double)_mediaPlayer.NaturalVideoWidth / _mediaPlayer.NaturalVideoHeight;

            Rect bounds = GetVideoDisplayBounds();

            // Initialize default crop box size (centered inside the video frame, 50% size)
            _cropRect.Width = bounds.Width * 0.5;
            _cropRect.Height = bounds.Height * 0.5;

            if (IsLockedRatio && _originalRatio > 0)
                _cropRect.Height = _cropRect.Width / _originalRatio;

            Canvas.SetLeft(_cropRect, bounds.Left + (bounds.Width - _cropRect.Width) / 2.0);
            Canvas.SetTop(_cropRect, bounds.Top + (bounds.Height - _cropRect.Height) / 2.0);

            _cropRect.Visibility = Visibility.Visible;
            UpdateHandles();
        }

        private void TogglePlayPause()
        {
            if (_isPlaying) Pause();
            else Play();
        }

        private void Play() { _mediaPlayer.Play(); _playPauseBtn.Content = "⏸"; _isPlaying = true; }
        private void Pause() { _mediaPlayer.Pause(); _playPauseBtn.Content = "▶"; _isPlaying = false; }

        private void UpdateHandles()
        {
            if (_cropRect.Visibility != Visibility.Visible) return;

            double l = Canvas.GetLeft(_cropRect);
            double t = Canvas.GetTop(_cropRect);
            double w = _cropRect.Width;
            double h = _cropRect.Height;
            double h2 = HANDLE_SIZE / 2;

            // TL, TR, BL, BR
            SetHandle(_handles[0], l - h2, t - h2);
            SetHandle(_handles[1], l + w - h2, t - h2);
            SetHandle(_handles[2], l - h2, t + h - h2);
            SetHandle(_handles[3], l + w - h2, t + h - h2);

            // T, B, L, R
            SetHandle(_handles[4], l + w / 2 - h2, t - h2);
            SetHandle(_handles[5], l + w / 2 - h2, t + h - h2);
            SetHandle(_handles[6], l - h2, t + h / 2 - h2);
            SetHandle(_handles[7], l + w - h2, t + h / 2 - h2);
        }

        private void SetHandle(System.Windows.Shapes.Rectangle handle, double x, double y)
        {
            Canvas.SetLeft(handle, x);
            Canvas.SetTop(handle, y);
            handle.Visibility = Visibility.Visible;
        }

        private HitType GetHitType(System.Windows.Point p)
        {
            double l = Canvas.GetLeft(_cropRect);
            double t = Canvas.GetTop(_cropRect);
            double r = l + _cropRect.Width;
            double b = t + _cropRect.Height;
            double h = HANDLE_SIZE;

            if (Hit(p, l, t, h)) return HitType.TL;
            if (Hit(p, r, t, h)) return HitType.TR;
            if (Hit(p, l, b, h)) return HitType.BL;
            if (Hit(p, r, b, h)) return HitType.BR;
            if (Hit(p, l + _cropRect.Width / 2, t, h)) return HitType.T;
            if (Hit(p, l + _cropRect.Width / 2, b, h)) return HitType.B;
            if (Hit(p, l, t + _cropRect.Height / 2, h)) return HitType.L;
            if (Hit(p, r, t + _cropRect.Height / 2, h)) return HitType.R;

            if (p.X > l && p.X < r && p.Y > t && p.Y < b) return HitType.Move;
            return HitType.None;
        }

        private bool Hit(System.Windows.Point p, double targetX, double targetY, double range)
        {
            return Math.Abs(p.X - targetX) < range && Math.Abs(p.Y - targetY) < range;
        }

        private void CropCanvas_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _lastMousePos = e.GetPosition(_cropCanvas);
            _currentHit = GetHitType(_lastMousePos);

            if (_currentHit != HitType.None)
                _cropCanvas.CaptureMouse();
        }

        private void CropCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var p = e.GetPosition(_cropCanvas);

            // Cursor updates
            var hit = _currentHit == HitType.None ? GetHitType(p) : _currentHit;
            switch (hit)
            {
                case HitType.TL: case HitType.BR: _cropCanvas.Cursor = System.Windows.Input.Cursors.SizeNWSE; break;
                case HitType.TR: case HitType.BL: _cropCanvas.Cursor = System.Windows.Input.Cursors.SizeNESW; break;
                case HitType.L: case HitType.R: _cropCanvas.Cursor = System.Windows.Input.Cursors.SizeWE; break;
                case HitType.T: case HitType.B: _cropCanvas.Cursor = System.Windows.Input.Cursors.SizeNS; break;
                case HitType.Move: _cropCanvas.Cursor = System.Windows.Input.Cursors.SizeAll; break;
                default: _cropCanvas.Cursor = System.Windows.Input.Cursors.Arrow; break;
            }

            // Keep player bar hidden while hovering over or dragging the cropping tool
            bool isUsingCropTool = (_currentHit != HitType.None) || (hit != HitType.None);
            if (isUsingCropTool)
            {
                _playerBar.Visibility = Visibility.Hidden;
                _hideTimer.Stop();
            }
            else
            {
                _playerBar.Visibility = Visibility.Visible;
                _hideTimer.Stop();
                _hideTimer.Start();
            }

            if (_currentHit == HitType.None) return;

            Rect bounds = GetVideoDisplayBounds();
            if (bounds.IsEmpty) return;

            const double minSize = 20.0;
            double dx = p.X - _lastMousePos.X;
            double dy = p.Y - _lastMousePos.Y;

            double oldL = Canvas.GetLeft(_cropRect);
            double oldT = Canvas.GetTop(_cropRect);
            double oldR = oldL + _cropRect.Width;
            double oldB = oldT + _cropRect.Height;

            double newL = oldL;
            double newT = oldT;
            double newW = _cropRect.Width;
            double newH = _cropRect.Height;

            if (_currentHit == HitType.Move)
            {
                newL = Math.Max(bounds.Left, Math.Min(bounds.Right - newW, oldL + dx));
                newT = Math.Max(bounds.Top, Math.Min(bounds.Bottom - newH, oldT + dy));
            }
            else
            {
                // Anchor opposite edges and clamp dragged edges to the video frame
                if (_currentHit == HitType.TL || _currentHit == HitType.L || _currentHit == HitType.BL)
                {
                    newL = Math.Max(bounds.Left, Math.Min(oldR - minSize, oldL + dx));
                    newW = oldR - newL;
                }
                else if (_currentHit == HitType.TR || _currentHit == HitType.R || _currentHit == HitType.BR)
                {
                    double newR = Math.Min(bounds.Right, Math.Max(oldL + minSize, oldR + dx));
                    newW = newR - oldL;
                }

                if (_currentHit == HitType.TL || _currentHit == HitType.T || _currentHit == HitType.TR)
                {
                    newT = Math.Max(bounds.Top, Math.Min(oldB - minSize, oldT + dy));
                    newH = oldB - newT;
                }
                else if (_currentHit == HitType.BL || _currentHit == HitType.B || _currentHit == HitType.BR)
                {
                    double newB = Math.Min(bounds.Bottom, Math.Max(oldT + minSize, oldB + dy));
                    newH = newB - oldT;
                }

                // Force aspect ratio lock within video bounds if enabled
                if (IsLockedRatio && _originalRatio > 0)
                {
                    if (_currentHit == HitType.L || _currentHit == HitType.R)
                    {
                        newH = newW / _originalRatio;
                        double maxH = bounds.Bottom - newT;
                        if (newH > maxH)
                        {
                            newH = maxH;
                            newW = newH * _originalRatio;
                            if (_currentHit == HitType.L)
                                newL = oldR - newW;
                        }
                    }
                    else
                    {
                        newW = newH * _originalRatio;
                        bool isLeftHandle = (_currentHit == HitType.TL || _currentHit == HitType.BL);
                        bool isTopHandle = (_currentHit == HitType.TL || _currentHit == HitType.T || _currentHit == HitType.TR);
                        double maxW = isLeftHandle ? (oldR - bounds.Left) : (bounds.Right - oldL);

                        if (newW > maxW)
                        {
                            newW = maxW;
                            newH = newW / _originalRatio;
                            if (isTopHandle)
                                newT = oldB - newH;
                        }

                        if (isLeftHandle)
                            newL = oldR - newW;
                    }
                }
            }

            Canvas.SetLeft(_cropRect, newL);
            Canvas.SetTop(_cropRect, newT);
            _cropRect.Width = newW;
            _cropRect.Height = newH;

            UpdateHandles();
            _lastMousePos = p;
        }

        private void CropCanvas_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_currentHit != HitType.None)
            {
                _currentHit = HitType.None;
                _cropCanvas.ReleaseMouseCapture();
                _cropCanvas.Cursor = System.Windows.Input.Cursors.Arrow;
            }
            else
            {
                TogglePlayPause();
            }
        }

        private Rect GetVideoDisplayBounds()
        {
            double canvasW = _cropCanvas.ActualWidth;
            double canvasH = _cropCanvas.ActualHeight;

            if (canvasW <= 0 || canvasH <= 0)
                return Rect.Empty;

            if (_mediaPlayer.NaturalVideoWidth <= 0 || _mediaPlayer.NaturalVideoHeight <= 0)
                return new Rect(0, 0, canvasW, canvasH);

            double videoRatio = (double)_mediaPlayer.NaturalVideoWidth / _mediaPlayer.NaturalVideoHeight;
            double controlRatio = canvasW / canvasH;

            double displayWidth, displayHeight, offsetX = 0, offsetY = 0;

            if (controlRatio > videoRatio)
            {
                displayHeight = canvasH;
                displayWidth = displayHeight * videoRatio;
                offsetX = (canvasW - displayWidth) / 2.0; // Pillarbox
            }
            else
            {
                displayWidth = canvasW;
                displayHeight = displayWidth / videoRatio;
                offsetY = (canvasH - displayHeight) / 2.0; // Letterbox
            }

            return new Rect(offsetX, offsetY, displayWidth, displayHeight);
        }

        private void ClampCropRectToBounds()
        {
            if (_cropRect.Visibility != Visibility.Visible) return;

            Rect bounds = GetVideoDisplayBounds();
            if (bounds.IsEmpty) return;

            double l = Canvas.GetLeft(_cropRect);
            double t = Canvas.GetTop(_cropRect);
            double w = Math.Min(_cropRect.Width, bounds.Width);
            double h = Math.Min(_cropRect.Height, bounds.Height);

            l = Math.Max(bounds.Left, Math.Min(bounds.Right - w, l));
            t = Math.Max(bounds.Top, Math.Min(bounds.Bottom - h, t));

            Canvas.SetLeft(_cropRect, l);
            Canvas.SetTop(_cropRect, t);
            _cropRect.Width = Math.Max(20.0, w);
            _cropRect.Height = Math.Max(20.0, h);
            UpdateHandles();
        }


        public System.Drawing.Rectangle GetVideoCropRect()
        {
            if (_mediaPlayer.NaturalVideoWidth == 0 ||
                _mediaPlayer.NaturalVideoHeight == 0 ||
                _cropRect.Visibility == Visibility.Hidden)
                return System.Drawing.Rectangle.Empty;

            Rect bounds = GetVideoDisplayBounds();

            if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
                return System.Drawing.Rectangle.Empty;

            // Convert UI coordinates into actual video pixel coordinates
            double scaleX = _mediaPlayer.NaturalVideoWidth / bounds.Width;
            double scaleY = _mediaPlayer.NaturalVideoHeight / bounds.Height;

            double cropUiX = Math.Max(0, Canvas.GetLeft(_cropRect) - bounds.Left);
            double cropUiY = Math.Max(0, Canvas.GetTop(_cropRect) - bounds.Top);

            double cropUiW = Math.Min(_cropRect.Width, bounds.Width - cropUiX);
            double cropUiH = Math.Min(_cropRect.Height, bounds.Height - cropUiY);

            // Convert to video coordinates
            int x = (int)Math.Floor(cropUiX * scaleX);
            int y = (int)Math.Floor(cropUiY * scaleY);

            int right = (int)Math.Ceiling((cropUiX + cropUiW) * scaleX);
            int bottom = (int)Math.Ceiling((cropUiY + cropUiH) * scaleY);

            // Clamp coordinates to actual video dimensions
            x = Math.Max(0, Math.Min(x, _mediaPlayer.NaturalVideoWidth));
            y = Math.Max(0, Math.Min(y, _mediaPlayer.NaturalVideoHeight));

            right = Math.Max(x, Math.Min(right, _mediaPlayer.NaturalVideoWidth));
            bottom = Math.Max(y, Math.Min(bottom, _mediaPlayer.NaturalVideoHeight));

            return new System.Drawing.Rectangle(
                x,
                y,
                right - x,
                bottom - y
            );
        }

    }
}