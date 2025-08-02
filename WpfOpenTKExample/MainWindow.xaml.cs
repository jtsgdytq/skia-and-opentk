using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Wpf;

namespace WpfOpenTKExample
{
    public partial class MainWindow : Window
    {
        private int shaderProgram;
        private int circleVAO, circleVBO, circleEBO, circleInstanceVBO;
        private int rectangleVAO, rectangleVBO, rectangleEBO, rectangleInstanceVBO;
        private int polygonVAO, polygonVBO, polygonEBO, polygonInstanceVBO;

        private List<Shape> circles = new List<Shape>();
        private List<Shape> rectangles = new List<Shape>();
        private List<Shape> polygons = new List<Shape>();
        private Random random = new Random();

        private Stopwatch renderTimer = new Stopwatch();
        private Queue<double> frameTimes = new Queue<double>();
        private int frameCount = 0;
        private bool initialized = false;
        private bool dataReady = false;

        private float[] circleVertices;
        private uint[] circleIndices;
        private float[] rectangleVertices;
        private uint[] rectangleIndices;
        private float[] polygonVertices;
        private uint[] polygonIndices;

        // 实例化数据数组
        private float[] circleInstanceData;
        private float[] rectangleInstanceData;
        private float[] polygonInstanceData;

        // 视图控制变量
        private Matrix4 viewMatrix = Matrix4.Identity;
        private Vector2 cameraPosition = Vector2.Zero;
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
        private bool isInitializing = false;

        public MainWindow()
        {
            InitializeComponent();

            if (glControl == null)
            {
                MessageBox.Show("GLWpfControl not found in XAML. Ensure x:Name='glControl' is set.");
                Close();
                return;
            }

            try
            {
                Console.WriteLine("Starting GLWpfControl initialization...");
                var settings = new GLWpfControlSettings { MajorVersion = 3, MinorVersion = 3 };
                glControl.Start(settings);
                glControl.Render += OnRender;
                Console.WriteLine("GLWpfControl started successfully.");

                // 设置状态更新定时器
                SetupStatusTimer();

                // 添加鼠标事件处理
                SetupMouseEvents();

                // 异步初始化数据
                InitializeDataAsync();

                Console.WriteLine("使用说明：");
                Console.WriteLine("- 左键拖拽：平移视图");
                Console.WriteLine("- 鼠标滚轮：缩放视图");
                Console.WriteLine("- R键：重置视图");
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
                    this.Title = $"OpenTK Viewer - FPS: {fps:F1} - Zoom: {zoomLevel:F3}x - Shapes: {(dataReady ? SHAPES_PER_TYPE * 3 : 0):N0}";
                }
            };
            statusTimer.Start();
        }

        private async void InitializeDataAsync()
        {
            if (isInitializing) return;
            isInitializing = true;

            try
            {
                // 在后台线程生成数据
                await Task.Run(() =>
                {
                    Console.WriteLine("开始生成图形数据...");
                    GenerateShapes();
                    CreateGeometryVertices();
                    PrepareInstanceData();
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
            finally
            {
                isInitializing = false;
            }
        }

        private void SetupMouseEvents()
        {
            glControl.MouseDown += OnMouseDown;
            glControl.MouseMove += OnMouseMove;
            glControl.MouseUp += OnMouseUp;
            glControl.MouseWheel += OnMouseWheel;
            glControl.MouseEnter += (s, e) => isMouseOverControl = true;
            glControl.MouseLeave += (s, e) => { isMouseOverControl = false; isPanning = false; };

            glControl.Focusable = true;
            glControl.KeyDown += OnGLControlKeyDown;
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                isPanning = true;
                lastMousePosition = e.GetPosition(glControl);
                glControl.CaptureMouse();
                glControl.Focus();
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (isPanning && e.LeftButton == MouseButtonState.Pressed)
            {
                Point currentPosition = e.GetPosition(glControl);
                Vector2 delta = new Vector2(
                    (float)(currentPosition.X - lastMousePosition.X) / (float)glControl.ActualWidth * 2.0f / zoomLevel,
                    -(float)(currentPosition.Y - lastMousePosition.Y) / (float)glControl.ActualHeight * 2.0f / zoomLevel
                );

                cameraPosition += delta;
                lastMousePosition = currentPosition;
                UpdateViewMatrix();
            }
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Released)
            {
                isPanning = false;
                glControl.ReleaseMouseCapture();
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
                Point mousePos = e.GetPosition(glControl);
                Vector2 mouseWorldPos = ScreenToWorld(mousePos);

                zoomLevel = newZoom;

                Vector2 newMouseWorldPos = ScreenToWorld(mousePos);
                cameraPosition += mouseWorldPos - newMouseWorldPos;

                UpdateViewMatrix();
            }
        }

        private void OnGLControlKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.R)
            {
                ResetView();
                Console.WriteLine("视图已重置");
            }
        }

        private Vector2 ScreenToWorld(Point screenPos)
        {
            if (glControl.ActualWidth <= 0 || glControl.ActualHeight <= 0)
                return Vector2.Zero;

            float x = (float)(screenPos.X / glControl.ActualWidth * 2.0 - 1.0) / zoomLevel + cameraPosition.X;
            float y = (float)(1.0 - screenPos.Y / glControl.ActualHeight * 2.0) / zoomLevel + cameraPosition.Y;
            return new Vector2(x, y);
        }

        private void ResetView()
        {
            cameraPosition = Vector2.Zero;
            zoomLevel = 1.0f;
            UpdateViewMatrix();
        }

        private void UpdateViewMatrix()
        {
            viewMatrix = Matrix4.CreateScale(zoomLevel) * Matrix4.CreateTranslation(-cameraPosition.X, -cameraPosition.Y, 0);
        }

        private void OnRender(TimeSpan delta)
        {
            try
            {
                // 如果数据还没准备好，只渲染背景
                if (!dataReady)
                {
                    GL.ClearColor(0.2f, 0.2f, 0.2f, 1.0f);
                    GL.Clear(ClearBufferMask.ColorBufferBit);
                    return;
                }

                if (!initialized)
                {
                    try
                    {
                        Console.WriteLine("Initializing OpenGL resources...");
                        CheckOpenGLError("Before initialization");

                        GL.Enable(EnableCap.Blend);
                        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

                        CreateShader();
                        SetupInstancedBuffers();
                        UpdateViewMatrix();

                        initialized = true;
                        Console.WriteLine("OpenGL resources initialized with instancing.");
                        CheckOpenGLError("After initialization");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"OpenGL initialization error: {ex.Message}");
                        return;
                    }
                }

                renderTimer.Restart();

                GL.ClearColor(0.1f, 0.1f, 0.1f, 1.0f);
                GL.Clear(ClearBufferMask.ColorBufferBit);

                GL.UseProgram(shaderProgram);

                // 设置视图矩阵
                int viewMatrixLocation = GL.GetUniformLocation(shaderProgram, "viewMatrix");
                GL.UniformMatrix4(viewMatrixLocation, false, ref viewMatrix);

                // 使用实例化渲染 - 分批处理以避免单次调用过大
                if (circles.Count > 0)
                    RenderInstancedShapes(circleVAO, circleIndices.Length, circles.Count);
                if (rectangles.Count > 0)
                    RenderInstancedShapes(rectangleVAO, rectangleIndices.Length, rectangles.Count);
                if (polygons.Count > 0)
                    RenderInstancedShapes(polygonVAO, polygonIndices.Length, polygons.Count);

                renderTimer.Stop();

                // 性能统计
                frameTimes.Enqueue(renderTimer.Elapsed.TotalMilliseconds);
                if (frameTimes.Count > 60)
                    frameTimes.Dequeue();

                frameCount++;

                // 减少控制台输出频率以避免UI阻塞
                if (frameCount % 120 == 0)
                {
                    double avgFrameTime = frameTimes.Average();
                    double fps = 1000.0 / avgFrameTime;
                    Console.WriteLine($"渲染时间: {avgFrameTime:F2}ms, FPS: {fps:F1}, 图形总数: {SHAPES_PER_TYPE * 3:N0}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Render error: {ex}");
                // 不显示消息框以避免进一步的UI问题
            }
        }

        private void CheckOpenGLError(string context)
        {
            ErrorCode error;
            while ((error = GL.GetError()) != ErrorCode.NoError)
            {
                Console.WriteLine($"OpenGL Error at {context}: {error}");
            }
        }

        private void CreateShader()
        {
            string vertexShaderSource = @"
                #version 330 core
                layout (location = 0) in vec2 aPosition;
                layout (location = 1) in vec2 aInstancePos;
                layout (location = 2) in float aInstanceRotation;
                layout (location = 3) in vec3 aInstanceColor;
                layout (location = 4) in float aInstanceScale;
                
                uniform mat4 viewMatrix;
                out vec3 fragColor;
                
                void main()
                {
                    float c = cos(aInstanceRotation);
                    float s = sin(aInstanceRotation);
                    
                    vec2 rotatedPos = vec2(
                        aPosition.x * c - aPosition.y * s,
                        aPosition.x * s + aPosition.y * c
                    ) * aInstanceScale;
                    
                    vec2 finalPos = rotatedPos + aInstancePos;
                    
                    gl_Position = viewMatrix * vec4(finalPos, 0.0, 1.0);
                    fragColor = aInstanceColor;
                }
            ";

            string fragmentShaderSource = @"
                #version 330 core
                in vec3 fragColor;
                out vec4 FragColor;
                void main()
                {
                    FragColor = vec4(fragColor, 1.0);
                }
            ";

            int vertexShader = CompileShader(ShaderType.VertexShader, vertexShaderSource);
            int fragmentShader = CompileShader(ShaderType.FragmentShader, fragmentShaderSource);

            shaderProgram = GL.CreateProgram();
            GL.AttachShader(shaderProgram, vertexShader);
            GL.AttachShader(shaderProgram, fragmentShader);
            GL.LinkProgram(shaderProgram);

            GL.GetProgram(shaderProgram, GetProgramParameterName.LinkStatus, out int pStatus);
            if (pStatus != 1)
            {
                string infoLog = GL.GetProgramInfoLog(shaderProgram);
                throw new Exception($"Shader program linking failed: {infoLog}");
            }

            GL.DeleteShader(vertexShader);
            GL.DeleteShader(fragmentShader);
        }

        private int CompileShader(ShaderType type, string source)
        {
            int shader = GL.CreateShader(type);
            GL.ShaderSource(shader, source);
            GL.CompileShader(shader);

            GL.GetShader(shader, ShaderParameter.CompileStatus, out int status);
            if (status != 1)
            {
                string infoLog = GL.GetShaderInfoLog(shader);
                GL.DeleteShader(shader);
                throw new Exception($"{type} compilation failed: {infoLog}");
            }

            return shader;
        }

        private void GenerateShapes()
        {
            // 分批生成以避免长时间阻塞
            const int batchSize = 1000;

            // 生成圆形
            for (int i = 0; i < SHAPES_PER_TYPE; i++)
            {
                circles.Add(new Shape
                {
                    Position = new Vector2((float)(random.NextDouble() * 6 - 3), (float)(random.NextDouble() * 6 - 3)),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new Vector3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble()),
                    Scale = (float)(random.NextDouble() * 0.015 + 0.005)
                });

                // 每批处理后让出CPU时间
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
                    Position = new Vector2((float)(random.NextDouble() * 6 - 3), (float)(random.NextDouble() * 6 - 3)),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new Vector3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble()),
                    Scale = (float)(random.NextDouble() * 0.015 + 0.005)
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
                    Position = new Vector2((float)(random.NextDouble() * 6 - 3), (float)(random.NextDouble() * 6 - 3)),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new Vector3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble()),
                    Scale = (float)(random.NextDouble() * 0.015 + 0.005)
                });

                if (i % batchSize == 0 && i > 0)
                {
                    System.Threading.Thread.Yield();
                }
            }
        }

        private void CreateGeometryVertices()
        {
            // 创建圆形顶点 (简化版本以提高性能)
            int segments = 12; // 减少段数提高性能
            List<float> vertices = new List<float>();
            List<uint> indices = new List<uint>();

            vertices.AddRange(new float[] { 0.0f, 0.0f });

            for (int i = 0; i <= segments; i++)
            {
                float angle = (float)(i * 2 * Math.PI / segments);
                vertices.AddRange(new float[] { (float)Math.Cos(angle), (float)Math.Sin(angle) });
            }

            for (uint i = 1; i <= segments; i++)
            {
                indices.AddRange(new uint[] { 0, i, i + 1 });
            }
            indices.AddRange(new uint[] { 0, (uint)(segments + 1), 1 });

            circleVertices = vertices.ToArray();
            circleIndices = indices.ToArray();

            // 创建矩形顶点
            rectangleVertices = new float[]
            {
                -1.0f, -1.0f,
                 1.0f, -1.0f,
                 1.0f,  1.0f,
                -1.0f,  1.0f
            };
            rectangleIndices = new uint[] { 0, 1, 2, 2, 3, 0 };

            // 创建六边形顶点
            int sides = 6;
            vertices.Clear();
            indices.Clear();

            vertices.AddRange(new float[] { 0.0f, 0.0f });

            for (int i = 0; i < sides; i++)
            {
                float angle = (float)(i * 2 * Math.PI / sides);
                vertices.AddRange(new float[] { (float)Math.Cos(angle), (float)Math.Sin(angle) });
            }

            for (uint i = 1; i < sides; i++)
            {
                indices.AddRange(new uint[] { 0, i, i + 1 });
            }
            indices.AddRange(new uint[] { 0, (uint)sides, 1 });

            polygonVertices = vertices.ToArray();
            polygonIndices = indices.ToArray();
        }

        private void PrepareInstanceData()
        {
            // 准备圆形实例数据
            circleInstanceData = new float[circles.Count * 7];
            for (int i = 0; i < circles.Count; i++)
            {
                int offset = i * 7;
                circleInstanceData[offset] = circles[i].Position.X;
                circleInstanceData[offset + 1] = circles[i].Position.Y;
                circleInstanceData[offset + 2] = circles[i].Rotation;
                circleInstanceData[offset + 3] = circles[i].Color.X;
                circleInstanceData[offset + 4] = circles[i].Color.Y;
                circleInstanceData[offset + 5] = circles[i].Color.Z;
                circleInstanceData[offset + 6] = circles[i].Scale;
            }

            // 准备矩形实例数据
            rectangleInstanceData = new float[rectangles.Count * 7];
            for (int i = 0; i < rectangles.Count; i++)
            {
                int offset = i * 7;
                rectangleInstanceData[offset] = rectangles[i].Position.X;
                rectangleInstanceData[offset + 1] = rectangles[i].Position.Y;
                rectangleInstanceData[offset + 2] = rectangles[i].Rotation;
                rectangleInstanceData[offset + 3] = rectangles[i].Color.X;
                rectangleInstanceData[offset + 4] = rectangles[i].Color.Y;
                rectangleInstanceData[offset + 5] = rectangles[i].Color.Z;
                rectangleInstanceData[offset + 6] = rectangles[i].Scale;
            }

            // 准备多边形实例数据
            polygonInstanceData = new float[polygons.Count * 7];
            for (int i = 0; i < polygons.Count; i++)
            {
                int offset = i * 7;
                polygonInstanceData[offset] = polygons[i].Position.X;
                polygonInstanceData[offset + 1] = polygons[i].Position.Y;
                polygonInstanceData[offset + 2] = polygons[i].Rotation;
                polygonInstanceData[offset + 3] = polygons[i].Color.X;
                polygonInstanceData[offset + 4] = polygons[i].Color.Y;
                polygonInstanceData[offset + 5] = polygons[i].Color.Z;
                polygonInstanceData[offset + 6] = polygons[i].Scale;
            }
        }

        private void SetupInstancedBuffers()
        {
            try
            {
                SetupInstancedGeometry(ref circleVAO, ref circleVBO, ref circleEBO, ref circleInstanceVBO,
                                     circleVertices, circleIndices, circleInstanceData);

                SetupInstancedGeometry(ref rectangleVAO, ref rectangleVBO, ref rectangleEBO, ref rectangleInstanceVBO,
                                     rectangleVertices, rectangleIndices, rectangleInstanceData);

                SetupInstancedGeometry(ref polygonVAO, ref polygonVBO, ref polygonEBO, ref polygonInstanceVBO,
                                     polygonVertices, polygonIndices, polygonInstanceData);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Buffer setup error: {ex.Message}");
                throw;
            }
        }

        private void SetupInstancedGeometry(ref int VAO, ref int VBO, ref int EBO, ref int instanceVBO,
                                          float[] vertices, uint[] indices, float[] instanceData)
        {
            VAO = GL.GenVertexArray();
            VBO = GL.GenBuffer();
            EBO = GL.GenBuffer();
            instanceVBO = GL.GenBuffer();

            GL.BindVertexArray(VAO);

            // 设置几何顶点数据
            GL.BindBuffer(BufferTarget.ArrayBuffer, VBO);
            GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * sizeof(float), vertices, BufferUsageHint.StaticDraw);

            // 设置索引数据
            GL.BindBuffer(BufferTarget.ElementArrayBuffer, EBO);
            GL.BufferData(BufferTarget.ElementArrayBuffer, indices.Length * sizeof(uint), indices, BufferUsageHint.StaticDraw);

            // 设置顶点位置属性
            GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), IntPtr.Zero);
            GL.EnableVertexAttribArray(0);

            // 设置实例数据
            GL.BindBuffer(BufferTarget.ArrayBuffer, instanceVBO);
            GL.BufferData(BufferTarget.ArrayBuffer, instanceData.Length * sizeof(float), instanceData, BufferUsageHint.StaticDraw);

            // 实例位置
            GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 7 * sizeof(float), IntPtr.Zero);
            GL.EnableVertexAttribArray(1);
            GL.VertexAttribDivisor(1, 1);

            // 实例旋转
            GL.VertexAttribPointer(2, 1, VertexAttribPointerType.Float, false, 7 * sizeof(float), (IntPtr)(2 * sizeof(float)));
            GL.EnableVertexAttribArray(2);
            GL.VertexAttribDivisor(2, 1);

            // 实例颜色
            GL.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false, 7 * sizeof(float), (IntPtr)(3 * sizeof(float)));
            GL.EnableVertexAttribArray(3);
            GL.VertexAttribDivisor(3, 1);

            // 实例缩放
            GL.VertexAttribPointer(4, 1, VertexAttribPointerType.Float, false, 7 * sizeof(float), (IntPtr)(6 * sizeof(float)));
            GL.EnableVertexAttribArray(4);
            GL.VertexAttribDivisor(4, 1);

            GL.BindVertexArray(0);
        }

        private void RenderInstancedShapes(int VAO, int indexCount, int instanceCount)
        {
            GL.BindVertexArray(VAO);
            GL.DrawElementsInstanced(PrimitiveType.Triangles, indexCount, DrawElementsType.UnsignedInt, IntPtr.Zero, instanceCount);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
            else if (e.Key == Key.R)
                ResetView();
            base.OnKeyDown(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            // 停止定时器
            statusTimer?.Stop();

            try
            {
                // 清理OpenGL资源
                if (initialized)
                {
                    GL.DeleteBuffer(circleVBO);
                    GL.DeleteBuffer(circleEBO);
                    GL.DeleteBuffer(circleInstanceVBO);
                    GL.DeleteVertexArray(circleVAO);

                    GL.DeleteBuffer(rectangleVBO);
                    GL.DeleteBuffer(rectangleEBO);
                    GL.DeleteBuffer(rectangleInstanceVBO);
                    GL.DeleteVertexArray(rectangleVAO);

                    GL.DeleteBuffer(polygonVBO);
                    GL.DeleteBuffer(polygonEBO);
                    GL.DeleteBuffer(polygonInstanceVBO);
                    GL.DeleteVertexArray(polygonVAO);

                    GL.DeleteProgram(shaderProgram);
                }

                if (frameTimes.Count > 0)
                {
                    double avgTime = frameTimes.Average();
                    double avgFps = 1000.0 / avgTime;
                    Console.WriteLine("\n=== 最终渲染性能统计 ===");
                    Console.WriteLine($"总图形数: {(dataReady ? SHAPES_PER_TYPE * 3 : 0):N0}");
                    Console.WriteLine($"平均每帧渲染时间: {avgTime:F2}ms");
                    Console.WriteLine($"平均FPS: {avgFps:F1}");
                    Console.WriteLine($"每秒渲染图形数: {(dataReady ? SHAPES_PER_TYPE * 3 * avgFps : 0):F0}");
                    Console.WriteLine("使用实例化渲染技术优化");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Cleanup error: {ex.Message}");
            }

            base.OnClosed(e);
        }
    }

    public class Shape
    {
        public Vector2 Position;
        public float Rotation;
        public Vector3 Color;
        public float Scale;
    }
}