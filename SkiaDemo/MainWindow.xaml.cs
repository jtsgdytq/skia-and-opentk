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

        // View control variables
        private float cameraX = 0;
        private float cameraY = 0;
        private float zoomLevel = 1.0f;
        private const float MIN_ZOOM = 0.01f;
        private const float MAX_ZOOM = 50.0f;

        // Mouse interaction variables
        private bool isPanning = false;
        private Point lastMousePosition;
        private bool isMouseOverControl = false;

        // Performance statistics and configuration
        private const int SHAPES_PER_TYPE = 10000; // Number of shapes per type
        private DispatcherTimer statusTimer;
        private DispatcherTimer renderTimer2;

        // SkiaSharp precompiled graphic paths and brushes
        private SKPath circlePath;
        private SKPath rectanglePath;
        private SKPath polygonPath;
        private SKPaint shapePaint;

        // Frustum culling optimization
        private SKRect viewBounds;
        private bool enableCulling = true;

        public MainWindow()
        {
            InitializeComponent();

            GetSkiaBackendType();

            if (skiaCanvas == null)
            {
                MessageBox.Show("SKElement not found in XAML. Ensure x:Name='skiaCanvas' is set.");
                Close();
                return;
            }

            try
            {
                Debug.WriteLine("Starting SkiaSharp initialization...");

                // Setup SkiaSharp events
                skiaCanvas.PaintSurface += OnPaintSurface;

                // Setup status update timer
                SetupStatusTimer();
                SetupRenderTimer();

                // Add mouse event handling
                SetupMouseEvents();

                // Pre-create drawing resources
                InitializeSkiaResources();

                // Asynchronously initialize data
                InitializeDataAsync();

                Debug.WriteLine("Controls:");
                Debug.WriteLine("- Left drag: Pan view");
                Debug.WriteLine("- Mouse wheel: Zoom view");
                Debug.WriteLine("- R key: Reset view");
                Debug.WriteLine("- C key: Toggle frustum culling");
                Debug.WriteLine("- ESC key: Exit program");
                Debug.WriteLine("Generating shape data, please wait...");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Initialization failed: {ex.Message}");
                Debug.WriteLine($"Initialization error: {ex}");
                Close();
            }
        }

        private void InitializeSkiaResources()
        {
            // Create reusable paint
            shapePaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };

            // Pre-create circle path
            circlePath = new SKPath();
            circlePath.AddCircle(0, 0, 1);

            // Pre-create rectangle path - Fix AddRect call
            rectanglePath = new SKPath();
            rectanglePath.AddRect(new SKRect(-1, -1, 1, 1)); // Use SKRect struct

            // Pre-create hexagon path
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
            // 60 FPS render timer
            renderTimer2 = new DispatcherTimer();
            renderTimer2.Interval = TimeSpan.FromMilliseconds(16.67); // ~60 FPS
            renderTimer2.Tick += (s, e) => skiaCanvas.InvalidateVisual();
            renderTimer2.Start();
        }

        private async void InitializeDataAsync()
        {
            try
            {
                // Generate data on background thread
                await Task.Run(() =>
                {
                    Debug.WriteLine("Starting shape data generation...");
                    GenerateShapes();
                    Debug.WriteLine("Shape data generation completed");
                });

                // Return to UI thread to update status
                Dispatcher.Invoke(() =>
                {
                    dataReady = true;
                    Debug.WriteLine($"Data ready: {SHAPES_PER_TYPE:N0} circles, {SHAPES_PER_TYPE:N0} rectangles, {SHAPES_PER_TYPE:N0} polygons");
                    Debug.WriteLine($"Total shapes: {SHAPES_PER_TYPE * 3:N0}");
                    Debug.WriteLine("Starting render...");
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Data initialization error: {ex.Message}");
                MessageBox.Show($"Data initialization failed: {ex.Message}");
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
                // Zoom centered on mouse
                Point mousePos = e.GetPosition(skiaCanvas);

                // Convert mouse position to world coordinates
                float mouseWorldX = (float)((mousePos.X - skiaCanvas.ActualWidth / 2) / zoomLevel + cameraX);
                float mouseWorldY = (float)((mousePos.Y - skiaCanvas.ActualHeight / 2) / zoomLevel + cameraY);

                zoomLevel = newZoom;

                // Recalculate camera position to keep mouse position unchanged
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
                Debug.WriteLine("View reset");
            }
            else if (e.Key == Key.C)
            {
                enableCulling = !enableCulling;
                Debug.WriteLine($"Frustum culling: {(enableCulling ? "ON" : "OFF")}");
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

        private void OnPaintSurface(object sender, SKPaintGLSurfaceEventArgs e)
        {
            try
            {
                var canvas = e.Surface.Canvas;

                if (!dataReady)
                {
                    // Show loading screen when data is not ready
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

                canvas.Clear(new SKColor(25, 25, 25)); // Dark background

                // Set transformation matrix - Fix coordinate system
                canvas.Save();

                // Move to canvas center
                canvas.Translate(e.Info.Width / 2f, e.Info.Height / 2f);

                // Apply scaling
                canvas.Scale(zoomLevel, zoomLevel);

                // Apply camera offset
                canvas.Translate(-cameraX, -cameraY);

                // Update view bounds for culling
                UpdateViewBounds(e.Info.Width, e.Info.Height);

                int renderedCount = 0;

                // Render all shapes
                renderedCount += RenderShapes(canvas, circles, ShapeType.Circle);
                renderedCount += RenderShapes(canvas, rectangles, ShapeType.Rectangle);
                renderedCount += RenderShapes(canvas, polygons, ShapeType.Polygon);

                canvas.Restore();

                // Display debug info
                DrawDebugInfo(canvas, e.Info, renderedCount);

                renderTimer.Stop();

                // Performance statistics
                frameTimes.Enqueue(renderTimer.Elapsed.TotalMilliseconds);
                if (frameTimes.Count > 60)
                    frameTimes.Dequeue();

                frameCount++;

                // Reduce console output frequency
                if (frameCount % 120 == 0)
                {
                    double avgFrameTime = frameTimes.Average();
                    double fps = 1000.0 / avgFrameTime;
                    Debug.WriteLine($"Render time: {avgFrameTime:F2}ms, FPS: {fps:F1}, Rendered: {renderedCount:N0}/{SHAPES_PER_TYPE * 3:N0}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Render error: {ex}");
            }
        }

        private int RenderShapes(SKCanvas canvas, List<Shape> shapes, ShapeType shapeType)
        {
            if (shapes.Count == 0) return 0;

            int renderedCount = 0;
            SKPath basePath = null;

            // Select base path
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
                // Frustum culling optimization
                if (enableCulling && !IsShapeVisible(shape))
                    continue;

                canvas.Save();

                // Apply transformation
                canvas.Translate(shape.Position.X, shape.Position.Y);
                canvas.Scale(shape.Scale, shape.Scale);
                canvas.RotateRadians(shape.Rotation);

                // Set color
                shapePaint.Color = new SKColor(
                    (byte)(shape.Color.X * 255),
                    (byte)(shape.Color.Y * 255),
                    (byte)(shape.Color.Z * 255)
                );

                // Draw shape
                canvas.DrawPath(basePath, shapePaint);

                canvas.Restore();
                renderedCount++;
            }

            return renderedCount;
        }

        private bool IsShapeVisible(Shape shape)
        {
            // Simple bounding box detection
            float margin = shape.Scale * 2; // Give some margin

            return shape.Position.X + margin >= viewBounds.Left &&
                   shape.Position.X - margin <= viewBounds.Right &&
                   shape.Position.Y + margin >= viewBounds.Top &&
                   shape.Position.Y - margin <= viewBounds.Bottom;
        }

        private string GetSkiaBackendType()
        {
            // skiaCanvas.GRContext 为 null 表示使用 CPU 渲染，否则为 GPU 渲染
            if (skiaCanvas.GRContext == null)
                return "CPU";
            else
                return "GPU";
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

                    canvas.DrawText($"Render Time: {avgFrameTime:F2}ms", 10, y, textPaint);
                    y += lineHeight;
                }

                canvas.DrawText($"Zoom: {zoomLevel:F3}x", 10, y, textPaint);
                y += lineHeight;

                canvas.DrawText($"Position: ({cameraX:F1}, {cameraY:F1})", 10, y, textPaint);
                y += lineHeight;

                canvas.DrawText($"Rendered: {renderedCount:N0} / {SHAPES_PER_TYPE * 3:N0}", 10, y, textPaint);
                y += lineHeight;

                canvas.DrawText($"Culling: {(enableCulling ? "ON" : "OFF")}", 10, y, textPaint);
                y += lineHeight;

                if (enableCulling)
                {
                    float cullingRatio = (float)renderedCount / (SHAPES_PER_TYPE * 3) * 100;
                    canvas.DrawText($"Visible: {cullingRatio:F1}%", 10, y, textPaint);
                    y += lineHeight;
                }

                // Show control instructions
                //y += 10; // Extra spacing
                //canvas.DrawText("Controls:", 10, y, textPaint);
                //y += lineHeight;

                using (var smallTextPaint = new SKPaint
                {
                    Color = SKColors.LightGray,
                    TextSize = 14,
                    IsAntialias = true,
                    Typeface = SKTypeface.Default
                })
                {
                    //canvas.DrawText("• Left drag: Pan view", 10, y, smallTextPaint);
                    //y += lineHeight;
                    //canvas.DrawText("• Mouse wheel: Zoom view", 10, y, smallTextPaint);
                    //y += lineHeight;
                    //canvas.DrawText("• R key: Reset view", 10, y, smallTextPaint);
                    //y += lineHeight;
                    //canvas.DrawText("• C key: Toggle culling", 10, y, smallTextPaint);
                    //y += lineHeight;
                    //canvas.DrawText("• ESC key: Exit program", 10, y, smallTextPaint);
                }
            }
        }

        private void GenerateShapes()
        {
            const int batchSize = 1000;
            const float worldSize = 2000f; // Increase world size

            // Generate circles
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

            // Generate rectangles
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

            // Generate polygons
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
                Debug.WriteLine($"Frustum culling: {(enableCulling ? "ON" : "OFF")}");
            }
            base.OnKeyDown(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            // Stop timers
            statusTimer?.Stop();
            renderTimer2?.Stop();

            try
            {
                // Clean up SkiaSharp resources
                shapePaint?.Dispose();
                circlePath?.Dispose();
                rectanglePath?.Dispose();
                polygonPath?.Dispose();

                if (frameTimes.Count > 0)
                {
                    double avgTime = frameTimes.Average();
                    double avgFps = 1000.0 / avgTime;
                    Debug.WriteLine("\n=== Final Rendering Performance Statistics ===");
                    Debug.WriteLine($"Total shapes: {(dataReady ? SHAPES_PER_TYPE * 3 : 0):N0}");
                    Debug.WriteLine($"Average frame time: {avgTime:F2}ms");
                    Debug.WriteLine($"Average FPS: {avgFps:F1}");
                    Debug.WriteLine($"Shapes rendered per second: {(dataReady ? SHAPES_PER_TYPE * 3 * avgFps : 0):F0}");
                    Debug.WriteLine("Using SkiaSharp 2D rendering engine");
                    // 检查当前渲染模式
                    Debug.WriteLine(skiaCanvas.GRContext?.GetMaxSurfaceSampleCount(SKColorType.Rgba8888));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Cleanup error: {ex.Message}");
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

    // SKPoint3 struct (if it doesn't exist)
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