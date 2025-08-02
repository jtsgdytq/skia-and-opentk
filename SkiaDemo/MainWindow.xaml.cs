using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;

namespace SkiaDemo
{
    public partial class MainWindow : Window
    {
        private List<Shape> circles = new List<Shape>();
        private List<Shape> rectangles = new List<Shape>();
        private List<Shape> polygons = new List<Shape>();
        private Random random = new Random();

        private Stopwatch renderTimer = new Stopwatch();
        private Queue<double> frameTimes = new Queue<double>();
        private int frameCount = 0;
        private bool dataReady = false;

        // 视图控制变量
        private float cameraX = 0;
        private float cameraY = 0;
        private float zoomLevel = 1.0f;
        private const float MIN_ZOOM = 0.01f;
        private const float MAX_ZOOM = 50.0f;

        // 鼠标交互变量
        private bool isPanning = false;
        private Point lastMousePosition;
        private bool isMouseOverControl = false;

        // 性能统计和配置
        private const int SHAPES_PER_TYPE = 10000; // 每种图形的数量
        private DispatcherTimer statusTimer;
        private DispatcherTimer renderTimer2;

        // SkiaSharp 预编译的图形路径和画笔
        private SKPath circlePath;
        private SKPath rectanglePath;
        private SKPath polygonPath;
        private SKPaint shapePaint;

        // 视锥剔除优化
        private SKRect viewBounds;
        private bool enableCulling = true;

        public MainWindow()
        {
            InitializeComponent();

            if (skiaCanvas == null)
            {
                MessageBox.Show("SKElement not found in XAML. Ensure x:Name='skiaCanvas' is set.");
                Close();
                return;
            }

            try
            {
                Console.WriteLine("Starting SkiaSharp initialization...");

                // 设置SkiaSharp事件
                skiaCanvas.PaintSurface += OnPaintSurface;

                // 设置状态更新定时器
                SetupStatusTimer();
                SetupRenderTimer();

                // 添加鼠标事件处理
                SetupMouseEvents();

                // 预创建绘图资源
                InitializeSkiaResources();

                // 异步初始化数据
                InitializeDataAsync();

                Console.WriteLine("使用说明：");
                Console.WriteLine("- 左键拖拽：平移视图");
                Console.WriteLine("- 鼠标滚轮：缩放视图");
                Console.WriteLine("- R键：重置视图");
                Console.WriteLine("- C键：切换视锥剔除");
                Console.WriteLine("- ESC键：退出程序");
                Console.WriteLine("正在生成图形数据，请稍候...");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Initialization failed: {ex.Message}");
                Console.WriteLine($"Initialization error: {ex}");
                Close();
            }
        }

        private void InitializeSkiaResources()
        {
            // 创建复用的画笔
            shapePaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };

            // 预创建圆形路径
            circlePath = new SKPath();
            circlePath.AddCircle(0, 0, 1);

            // 预创建矩形路径 - 修复AddRect调用
            rectanglePath = new SKPath();
            rectanglePath.AddRect(new SKRect(-1, -1, 1, 1)); // 使用SKRect结构体

            // 预创建六边形路径
            polygonPath = new SKPath();
            for (int i = 0; i < 6; i++)
            {
                float angle = (float)(i * Math.PI * 2 / 6);
                float x = (float)Math.Cos(angle);
                float y = (float)Math.Sin(angle);

                if (i == 0)
                    polygonPath.MoveTo(x, y);
                else
                    polygonPath.LineTo(x, y);
            }
            polygonPath.Close();
        }

        private void SetupStatusTimer()
        {
            statusTimer = new DispatcherTimer();
            statusTimer.Interval = TimeSpan.FromSeconds(1);
            statusTimer.Tick += (s, e) =>
            {
                if (frameTimes.Count > 0)
                {
                    double avgFrameTime = frameTimes.Average();
                    double fps = 1000.0 / avgFrameTime;
                    this.Title = $"SkiaSharp Viewer - FPS: {fps:F1} - Zoom: {zoomLevel:F3}x - Shapes: {(dataReady ? SHAPES_PER_TYPE * 3 : 0):N0} - Culling: {(enableCulling ? "ON" : "OFF")}";
                }
            };
            statusTimer.Start();
        }

        private void SetupRenderTimer()
        {
            // 60 FPS 渲染定时器
            renderTimer2 = new DispatcherTimer();
            renderTimer2.Interval = TimeSpan.FromMilliseconds(16.67); // ~60 FPS
            renderTimer2.Tick += (s, e) => skiaCanvas.InvalidateVisual();
            renderTimer2.Start();
        }

        private async void InitializeDataAsync()
        {
            try
            {
                // 在后台线程生成数据
                await Task.Run(() =>
                {
                    Console.WriteLine("开始生成图形数据...");
                    GenerateShapes();
                    Console.WriteLine("图形数据生成完成");
                });

                // 回到UI线程更新状态
                Dispatcher.Invoke(() =>
                {
                    dataReady = true;
                    Console.WriteLine($"数据准备完成：圆形{SHAPES_PER_TYPE:N0}个，矩形{SHAPES_PER_TYPE:N0}个，多边形{SHAPES_PER_TYPE:N0}个");
                    Console.WriteLine($"总计图形数：{SHAPES_PER_TYPE * 3:N0}个");
                    Console.WriteLine("开始渲染...");
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"数据初始化错误: {ex.Message}");
                MessageBox.Show($"数据初始化失败: {ex.Message}");
            }
        }

        private void SetupMouseEvents()
        {
            skiaCanvas.MouseDown += OnMouseDown;
            skiaCanvas.MouseMove += OnMouseMove;
            skiaCanvas.MouseUp += OnMouseUp;
            skiaCanvas.MouseWheel += OnMouseWheel;
            skiaCanvas.MouseEnter += (s, e) => isMouseOverControl = true;
            skiaCanvas.MouseLeave += (s, e) => { isMouseOverControl = false; isPanning = false; };

            skiaCanvas.Focusable = true;
            skiaCanvas.KeyDown += OnSkiaCanvasKeyDown;
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                isPanning = true;
                lastMousePosition = e.GetPosition(skiaCanvas);
                skiaCanvas.CaptureMouse();
                skiaCanvas.Focus();
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (isPanning && e.LeftButton == MouseButtonState.Pressed)
            {
                Point currentPosition = e.GetPosition(skiaCanvas);

                float deltaX = (float)(currentPosition.X - lastMousePosition.X) / zoomLevel;
                float deltaY = (float)(currentPosition.Y - lastMousePosition.Y) / zoomLevel;

                cameraX -= deltaX;
                cameraY -= deltaY;

                lastMousePosition = currentPosition;
                UpdateViewBounds();
            }
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Released)
            {
                isPanning = false;
                skiaCanvas.ReleaseMouseCapture();
            }
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!isMouseOverControl) return;

            float zoomFactor = e.Delta > 0 ? 1.1f : 0.9f;
            float newZoom = zoomLevel * zoomFactor;

            newZoom = Math.Max(MIN_ZOOM, Math.Min(MAX_ZOOM, newZoom));

            if (Math.Abs(newZoom - zoomLevel) > 0.001f)
            {
                // 以鼠标为中心缩放
                Point mousePos = e.GetPosition(skiaCanvas);

                // 转换鼠标位置到世界坐标
                float mouseWorldX = (float)((mousePos.X - skiaCanvas.ActualWidth / 2) / zoomLevel + cameraX);
                float mouseWorldY = (float)((mousePos.Y - skiaCanvas.ActualHeight / 2) / zoomLevel + cameraY);

                zoomLevel = newZoom;

                // 重新计算相机位置以保持鼠标位置不变
                float newMouseWorldX = (float)((mousePos.X - skiaCanvas.ActualWidth / 2) / zoomLevel + cameraX);
                float newMouseWorldY = (float)((mousePos.Y - skiaCanvas.ActualHeight / 2) / zoomLevel + cameraY);

                cameraX += mouseWorldX - newMouseWorldX;
                cameraY += mouseWorldY - newMouseWorldY;

                UpdateViewBounds();
            }
        }

        private void OnSkiaCanvasKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.R)
            {
                ResetView();
                Console.WriteLine("视图已重置");
            }
            else if (e.Key == Key.C)
            {
                enableCulling = !enableCulling;
                Console.WriteLine($"视锥剔除: {(enableCulling ? "开启" : "关闭")}");
            }
        }

        private void UpdateViewBounds(int canvasWidth = 0, int canvasHeight = 0)
        {
            float width = canvasWidth > 0 ? canvasWidth : (float)skiaCanvas.ActualWidth;
            float height = canvasHeight > 0 ? canvasHeight : (float)skiaCanvas.ActualHeight;

            if (width <= 0 || height <= 0) return;

            float halfWidth = width / (2 * zoomLevel);
            float halfHeight = height / (2 * zoomLevel);

            viewBounds = new SKRect(
                cameraX - halfWidth,
                cameraY - halfHeight,
                cameraX + halfWidth,
                cameraY + halfHeight
            );
        }

        private void ResetView()
        {
            cameraX = 0;
            cameraY = 0;
            zoomLevel = 1.0f;
            UpdateViewBounds();
        }

        private void OnPaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            try
            {
                var canvas = e.Surface.Canvas;

                if (!dataReady)
                {
                    // 数据未准备好时显示加载画面
                    canvas.Clear(SKColors.DarkGray);

                    using (var textPaint = new SKPaint
                    {
                        Color = SKColors.White,
                        TextSize = 24,
                        IsAntialias = true,
                        Typeface = SKTypeface.Default
                    })
                    {
                        string text = "Loading...";
                        float x = (e.Info.Width - textPaint.MeasureText(text)) / 2;
                        float y = e.Info.Height / 2;
                        canvas.DrawText(text, x, y, textPaint);
                    }
                    return;
                }

                renderTimer.Restart();

                canvas.Clear(new SKColor(25, 25, 25)); // 深色背景

                // 设置变换矩阵 - 修复坐标系统
                canvas.Save();

                // 移动到画布中心
                canvas.Translate(e.Info.Width / 2f, e.Info.Height / 2f);

                // 应用缩放
                canvas.Scale(zoomLevel, zoomLevel);

                // 应用相机偏移
                canvas.Translate(-cameraX, -cameraY);

                // 更新视图边界用于剔除
                UpdateViewBounds(e.Info.Width, e.Info.Height);

                int renderedCount = 0;

                // 渲染所有图形
                renderedCount += RenderShapes(canvas, circles, ShapeType.Circle);
                renderedCount += RenderShapes(canvas, rectangles, ShapeType.Rectangle);
                renderedCount += RenderShapes(canvas, polygons, ShapeType.Polygon);

                canvas.Restore();

                // 显示调试信息
                DrawDebugInfo(canvas, e.Info, renderedCount);

                renderTimer.Stop();

                // 性能统计
                frameTimes.Enqueue(renderTimer.Elapsed.TotalMilliseconds);
                if (frameTimes.Count > 60)
                    frameTimes.Dequeue();

                frameCount++;

                // 减少控制台输出频率
                if (frameCount % 120 == 0)
                {
                    double avgFrameTime = frameTimes.Average();
                    double fps = 1000.0 / avgFrameTime;
                    Console.WriteLine($"渲染时间: {avgFrameTime:F2}ms, FPS: {fps:F1}, 渲染图形: {renderedCount:N0}/{SHAPES_PER_TYPE * 3:N0}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Render error: {ex}");
            }
        }

        private int RenderShapes(SKCanvas canvas, List<Shape> shapes, ShapeType shapeType)
        {
            if (shapes.Count == 0) return 0;

            int renderedCount = 0;
            SKPath basePath = null;

            // 选择基础路径
            switch (shapeType)
            {
                case ShapeType.Circle:
                    basePath = circlePath;
                    break;
                case ShapeType.Rectangle:
                    basePath = rectanglePath;
                    break;
                case ShapeType.Polygon:
                    basePath = polygonPath;
                    break;
            }

            foreach (var shape in shapes)
            {
                // 视锥剔除优化
                if (enableCulling && !IsShapeVisible(shape))
                    continue;

                canvas.Save();

                // 应用变换
                canvas.Translate(shape.Position.X, shape.Position.Y);
                canvas.Scale(shape.Scale, shape.Scale);
                canvas.RotateRadians(shape.Rotation);

                // 设置颜色
                shapePaint.Color = new SKColor(
                    (byte)(shape.Color.X * 255),
                    (byte)(shape.Color.Y * 255),
                    (byte)(shape.Color.Z * 255)
                );

                // 绘制图形
                canvas.DrawPath(basePath, shapePaint);

                canvas.Restore();
                renderedCount++;
            }

            return renderedCount;
        }

        private bool IsShapeVisible(Shape shape)
        {
            // 简单的边界框检测
            float margin = shape.Scale * 2; // 给一些边距

            return shape.Position.X + margin >= viewBounds.Left &&
                   shape.Position.X - margin <= viewBounds.Right &&
                   shape.Position.Y + margin >= viewBounds.Top &&
                   shape.Position.Y - margin <= viewBounds.Bottom;
        }

        private void DrawDebugInfo(SKCanvas canvas, SKImageInfo info, int renderedCount)
        {
            using (var textPaint = new SKPaint
            {
                Color = SKColors.White,
                TextSize = 16,
                IsAntialias = true,
                Typeface = SKTypeface.Default
            })
            {
                float y = 25;
                float lineHeight = 20;

                if (frameTimes.Count > 0)
                {
                    double avgFrameTime = frameTimes.Average();
                    double fps = 1000.0 / avgFrameTime;

                    canvas.DrawText($"FPS: {fps:F1}", 10, y, textPaint);
                    y += lineHeight;

                    canvas.DrawText($"渲染时间: {avgFrameTime:F2}ms", 10, y, textPaint);
                    y += lineHeight;
                }

                canvas.DrawText($"缩放: {zoomLevel:F3}x", 10, y, textPaint);
                y += lineHeight;

                canvas.DrawText($"位置: ({cameraX:F1}, {cameraY:F1})", 10, y, textPaint);
                y += lineHeight;

                canvas.DrawText($"渲染数量: {renderedCount:N0} / {SHAPES_PER_TYPE * 3:N0}", 10, y, textPaint);
                y += lineHeight;

                canvas.DrawText($"剔除: {(enableCulling ? "开启" : "关闭")}", 10, y, textPaint);
                y += lineHeight;

                if (enableCulling)
                {
                    float cullingRatio = (float)renderedCount / (SHAPES_PER_TYPE * 3) * 100;
                    canvas.DrawText($"可见率: {cullingRatio:F1}%", 10, y, textPaint);
                    y += lineHeight;
                }

                // 显示控制说明
                y += 10; // 额外间距
                canvas.DrawText("控制说明:", 10, y, textPaint);
                y += lineHeight;

                using (var smallTextPaint = new SKPaint
                {
                    Color = SKColors.LightGray,
                    TextSize = 14,
                    IsAntialias = true,
                    Typeface = SKTypeface.Default
                })
                {
                    canvas.DrawText("• 左键拖拽：平移视图", 10, y, smallTextPaint);
                    y += lineHeight;
                    canvas.DrawText("• 鼠标滚轮：缩放视图", 10, y, smallTextPaint);
                    y += lineHeight;
                    canvas.DrawText("• R键：重置视图", 10, y, smallTextPaint);
                    y += lineHeight;
                    canvas.DrawText("• C键：切换视锥剔除", 10, y, smallTextPaint);
                    y += lineHeight;
                    canvas.DrawText("• ESC键：退出程序", 10, y, smallTextPaint);
                }
            }
        }

        private void GenerateShapes()
        {
            const int batchSize = 1000;
            const float worldSize = 2000f; // 增加世界尺寸

            // 生成圆形
            for (int i = 0; i < SHAPES_PER_TYPE; i++)
            {
                circles.Add(new Shape
                {
                    Position = new SKPoint(
                        (float)(random.NextDouble() * worldSize - worldSize / 2),
                        (float)(random.NextDouble() * worldSize - worldSize / 2)
                    ),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new SKPoint3(
                        (float)random.NextDouble(),
                        (float)random.NextDouble(),
                        (float)random.NextDouble()
                    ),
                    Scale = (float)(random.NextDouble() * 8 + 2)
                });

                if (i % batchSize == 0 && i > 0)
                {
                    System.Threading.Thread.Yield();
                }
            }

            // 生成矩形
            for (int i = 0; i < SHAPES_PER_TYPE; i++)
            {
                rectangles.Add(new Shape
                {
                    Position = new SKPoint(
                        (float)(random.NextDouble() * worldSize - worldSize / 2),
                        (float)(random.NextDouble() * worldSize - worldSize / 2)
                    ),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new SKPoint3(
                        (float)random.NextDouble(),
                        (float)random.NextDouble(),
                        (float)random.NextDouble()
                    ),
                    Scale = (float)(random.NextDouble() * 8 + 2)
                });

                if (i % batchSize == 0 && i > 0)
                {
                    System.Threading.Thread.Yield();
                }
            }

            // 生成多边形
            for (int i = 0; i < SHAPES_PER_TYPE; i++)
            {
                polygons.Add(new Shape
                {
                    Position = new SKPoint(
                        (float)(random.NextDouble() * worldSize - worldSize / 2),
                        (float)(random.NextDouble() * worldSize - worldSize / 2)
                    ),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new SKPoint3(
                        (float)random.NextDouble(),
                        (float)random.NextDouble(),
                        (float)random.NextDouble()
                    ),
                    Scale = (float)(random.NextDouble() * 8 + 2)
                });

                if (i % batchSize == 0 && i > 0)
                {
                    System.Threading.Thread.Yield();
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
            else if (e.Key == Key.R)
                ResetView();
            else if (e.Key == Key.C)
            {
                enableCulling = !enableCulling;
                Console.WriteLine($"视锥剔除: {(enableCulling ? "开启" : "关闭")}");
            }
            base.OnKeyDown(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            // 停止定时器
            statusTimer?.Stop();
            renderTimer2?.Stop();

            try
            {
                // 清理SkiaSharp资源
                shapePaint?.Dispose();
                circlePath?.Dispose();
                rectanglePath?.Dispose();
                polygonPath?.Dispose();

                if (frameTimes.Count > 0)
                {
                    double avgTime = frameTimes.Average();
                    double avgFps = 1000.0 / avgTime;
                    Console.WriteLine("\n=== 最终渲染性能统计 ===");
                    Console.WriteLine($"总图形数: {(dataReady ? SHAPES_PER_TYPE * 3 : 0):N0}");
                    Console.WriteLine($"平均每帧渲染时间: {avgTime:F2}ms");
                    Console.WriteLine($"平均FPS: {avgFps:F1}");
                    Console.WriteLine($"每秒渲染图形数: {(dataReady ? SHAPES_PER_TYPE * 3 * avgFps : 0):F0}");
                    Console.WriteLine("使用SkiaSharp 2D渲染引擎");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Cleanup error: {ex.Message}");
            }

            base.OnClosed(e);
        }
    }

    public enum ShapeType
    {
        Circle,
        Rectangle,
        Polygon
    }

    public class Shape
    {
        public SKPoint Position;
        public float Rotation;
        public SKPoint3 Color;
        public float Scale;
    }

    // SKPoint3 结构体（如果不存在的话）
    public struct SKPoint3
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }

        public SKPoint3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }
}