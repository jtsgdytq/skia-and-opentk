using OpenTK.Mathematics;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace OpenGlWPF
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private OpenTKRenderer renderer;
        private bool isReady = false;
        private Stopwatch fpsTimer = new Stopwatch();
        private Queue<double> frameTimes = new Queue<double>();
        private int frameCount = 0;

        // 视图控制
        private float zoomLevel = 1.0f;
        private Vector2 panOffset = Vector2.Zero;
        private bool isDragging = false;
        private Point lastMousePos;
        private bool isPaused = false;

        public MainWindow()
        {
            InitializeComponent();
            renderer = new OpenTKRenderer();

            // 设置定时器更新FPS显示
            var timer = new System.Windows.Threading.DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(0.5);
            timer.Tick += UpdateUI;
            timer.Start();

            fpsTimer.Start();
        }

        private void OpenTkControl_OnReady()
        {
            renderer.Initialize();
            isReady = true;

            // 安全更新状态文本
            if (StatusText != null)
            {
                StatusText.Text = "OpenTK 初始化完成，生成30000个图形...";
            }

            // 初始化缩放文本显示
            UpdateZoomText();
        }

        private void OpenTkControl_OnRender(TimeSpan deltaTime)
        {
            if (!isReady || isPaused) return;

            var frameTimer = Stopwatch.StartNew();

            // 渲染
            renderer.Render(zoomLevel, panOffset);

            frameTimer.Stop();

            // 记录帧时间
            frameTimes.Enqueue(frameTimer.Elapsed.TotalMilliseconds);
            if (frameTimes.Count > 60)
                frameTimes.Dequeue();

            frameCount++;
        }

        private void UpdateUI(object sender, EventArgs e)
        {
            if (frameTimes.Count > 0 && FpsText != null)
            {
                double avgFrameTime = frameTimes.Average();
                double fps = 1000.0 / avgFrameTime;
                FpsText.Text = $"FPS: {fps:F1}";
            }
        }

        // 鼠标滚轮缩放
        private void OpenTkControl_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!isReady) return;

            float zoomFactor = e.Delta > 0 ? 1.1f : 0.9f;
            zoomLevel *= zoomFactor;
            zoomLevel = Math.Max(0.1f, Math.Min(10.0f, zoomLevel));

            // 安全更新滑块值
            if (ZoomSlider != null)
            {
                ZoomSlider.Value = zoomLevel;
            }
            UpdateZoomText();
        }

        // 鼠标拖拽平移
        private void OpenTkControl_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                isDragging = true;
                lastMousePos = e.GetPosition(OpenTkControl);
                OpenTkControl.CaptureMouse();
            }
        }

        private void OpenTkControl_MouseMove(object sender, MouseEventArgs e)
        {
            Point currentPos = e.GetPosition(OpenTkControl);

            if (isDragging && e.LeftButton == MouseButtonState.Pressed)
            {
                Vector2 deltaPos = new Vector2(
                    (float)(currentPos.X - lastMousePos.X) / (float)OpenTkControl.ActualWidth * 2.0f / zoomLevel,
                    -(float)(currentPos.Y - lastMousePos.Y) / (float)OpenTkControl.ActualHeight * 2.0f / zoomLevel
                );

                panOffset += deltaPos;
                lastMousePos = currentPos;
            }

            // 安全更新位置显示
            if (PositionText != null)
            {
                Vector2 worldPos = ScreenToWorld(currentPos);
                PositionText.Text = $"位置: ({worldPos.X:F2}, {worldPos.Y:F2})";
            }
        }

        private void OpenTkControl_MouseUp(object sender, MouseButtonEventArgs e)
        {
            isDragging = false;
            OpenTkControl.ReleaseMouseCapture();
        }

        private Vector2 ScreenToWorld(Point screenPos)
        {
            float x = (float)(screenPos.X / OpenTkControl.ActualWidth * 2.0 - 1.0) / zoomLevel + panOffset.X;
            float y = -(float)(screenPos.Y / OpenTkControl.ActualHeight * 2.0 - 1.0) / zoomLevel + panOffset.Y;
            return new Vector2(x, y);
        }

        private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            zoomLevel = (float)e.NewValue;
            UpdateZoomText();
        }

        private void UpdateZoomText()
        {
            // 检查控件是否已初始化
            if (ZoomText != null)
            {
                ZoomText.Text = $"{zoomLevel * 100:F0}%";
            }
        }

        private void BtnReset_Click(object sender, RoutedEventArgs e)
        {
            zoomLevel = 1.0f;
            panOffset = Vector2.Zero;

            // 安全更新控件
            if (ZoomSlider != null)
            {
                ZoomSlider.Value = 1.0;
            }
            UpdateZoomText();
        }

        private void BtnTogglePause_Click(object sender, RoutedEventArgs e)
        {
            isPaused = !isPaused;
            if (BtnTogglePause != null)
            {
                BtnTogglePause.Content = isPaused ? "继续" : "暂停";
            }
        }

        private void ChkShowStats_Changed(object sender, RoutedEventArgs e)
        {
            if (renderer != null)
                renderer.ShowStats = ChkShowStats.IsChecked == true;
        }

        private void OpenTkControl_KeyDown(object sender, KeyEventArgs e)
        {
            const float panSpeed = 0.1f;

            switch (e.Key)
            {
                case Key.W: panOffset.Y += panSpeed / zoomLevel; break;
                case Key.S: panOffset.Y -= panSpeed / zoomLevel; break;
                case Key.A: panOffset.X -= panSpeed / zoomLevel; break;
                case Key.D: panOffset.X += panSpeed / zoomLevel; break;
                case Key.R: BtnReset_Click(null, null); break;
                case Key.Space: BtnTogglePause_Click(null, null); break;
            }
        }
    }
}