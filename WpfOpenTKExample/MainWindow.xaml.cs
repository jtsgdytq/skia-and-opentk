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

        // Instance data arrays
        private float[] circleInstanceData;
        private float[] rectangleInstanceData;
        private float[] polygonInstanceData;

        // View control variables
        private Matrix4 viewMatrix = Matrix4.Identity;
        private Vector2 cameraPosition = Vector2.Zero;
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
        private bool isInitializing = false;

        // Frustum culling (can be implemented later)
        private bool enableCulling = true;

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
                Debug.WriteLine("Starting GLWpfControl initialization...");
                var settings = new GLWpfControlSettings { MajorVersion = 3, MinorVersion = 3 };
                glControl.Start(settings);
                glControl.Render += OnRender;
                Debug.WriteLine("GLWpfControl started successfully.");

                // Setup status update timer
                SetupStatusTimer();

                // Add mouse event handling
                SetupMouseEvents();

                // Asynchronously initialize data
                InitializeDataAsync();

               
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Initialization failed: {ex.Message}");
                Debug.WriteLine($"Initialization error: {ex}");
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
                    this.Title = $"OpenTK Viewer - FPS: {fps:F1} - Zoom: {zoomLevel:F3}x - Shapes: {(dataReady ? SHAPES_PER_TYPE * 3 : 0):N0} - Culling: {(enableCulling ? "ON" : "OFF")}";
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
                // Generate data on background thread
                await Task.Run(() =>
                {
                    Debug.WriteLine("Starting shape data generation...");
                    GenerateShapes();
                    CreateGeometryVertices();
                    PrepareInstanceData();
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

                // Calculate delta in pixels, then convert to world space
                float deltaPixelsX = (float)(currentPosition.X - lastMousePosition.X);
                float deltaPixelsY = (float)(currentPosition.Y - lastMousePosition.Y);

                // Convert pixel delta to world delta
                float deltaWorldX = deltaPixelsX / (float)glControl.ActualWidth * 2.0f / zoomLevel;
                float deltaWorldY = -deltaPixelsY / (float)glControl.ActualHeight * 2.0f / zoomLevel; // Flip Y

                cameraPosition.X -= deltaWorldX;
                cameraPosition.Y -= deltaWorldY;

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
            if (!isMouseOverControl) return; // 鼠标未悬停在 OpenGL 控件上时不处理

            // 获取当前鼠标在控件中的位置（像素坐标）
            Point mousePos = e.GetPosition(glControl);

            // 计算缩放因子：向上滚动放大，向下滚动缩小
            float zoomFactor = e.Delta > 0 ? 1.1f : 0.9f;

            // 计算新的缩放值，并限制在最小值和最大值之间
            float newZoom = Math.Clamp(zoomLevel * zoomFactor, MIN_ZOOM, MAX_ZOOM);

            // 只有缩放发生了实际变化才继续
            if (Math.Abs(newZoom - zoomLevel) > 0.001f)
            {
                // 在缩放前，鼠标所在的位置对应的世界坐标
                Vector2 worldPosBeforeZoom = ScreenToWorld(mousePos);

                // 更新缩放值
                zoomLevel = newZoom;

                // 更新视图矩阵（用于后续计算）
                UpdateViewMatrix();

                // 在缩放后，鼠标相同位置对应的新的世界坐标
                Vector2 worldPosAfterZoom = ScreenToWorld(mousePos);

                // 计算世界坐标的偏移（需要补偿的位移）
                Vector2 delta = worldPosBeforeZoom - worldPosAfterZoom;

                // 调整摄像机位置，使缩放过程保持鼠标下的内容固定
                cameraPosition += delta;

                // 再次更新视图矩阵以应用摄像机位移
                UpdateViewMatrix();
            }
        }


        private void OnGLControlKeyDown(object sender, KeyEventArgs e)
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

        private Vector2 ScreenToWorld(Point screenPos)
        {
            if (glControl.ActualWidth <= 0 || glControl.ActualHeight <= 0)
                return Vector2.Zero;

            // Convert screen coordinates to normalized coordinates (0 to 1)
            float normX = (float)(screenPos.X / glControl.ActualWidth);
            float normY = (float)(screenPos.Y / glControl.ActualHeight);

            // Convert to centered coordinates (-0.5 to 0.5)
            float centerX = normX - 0.5f;
            float centerY = 0.5f - normY; // Flip Y axis for OpenGL

            // Convert to world coordinates
            float worldX = centerX * 2.0f / zoomLevel + cameraPosition.X;
            float worldY = centerY * 2.0f / zoomLevel + cameraPosition.Y;

            return new Vector2(worldX, worldY);
        }

        private void ResetView()
        {
            cameraPosition = Vector2.Zero;
            zoomLevel = 1.0f;
            UpdateViewMatrix();
        }

        private void UpdateViewMatrix()
        {
            //viewMatrix = Matrix4.CreateScale(zoomLevel) * Matrix4.CreateTranslation(-cameraPosition.X, -cameraPosition.Y, 0);
            viewMatrix = Matrix4.CreateTranslation(-cameraPosition.X, -cameraPosition.Y, 0) * Matrix4.CreateScale(zoomLevel);
        }

        private void OnRender(TimeSpan delta)
        {
            try
            {
                // If data is not ready, only render background
                if (!dataReady)
                {
                    GL.ClearColor(0.2f, 0.2f, 0.2f, 1.0f);
                    GL.Clear(ClearBufferMask.ColorBufferBit);

                    // Draw loading text (simplified - would need text rendering setup for proper implementation)
                    return;
                }

                if (!initialized)
                {
                    try
                    {
                        Debug.WriteLine("Initializing OpenGL resources...");
                        CheckOpenGLError("Before initialization");

                        GL.Enable(EnableCap.Blend);
                        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

                        CreateShader();
                        SetupInstancedBuffers();
                        UpdateViewMatrix();

                        initialized = true;
                        Debug.WriteLine("OpenGL resources initialized with instancing.");
                        CheckOpenGLError("After initialization");
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"OpenGL initialization error: {ex.Message}");
                        return;
                    }
                }

                renderTimer.Restart();

                GL.ClearColor(0.1f, 0.1f, 0.1f, 1.0f); // Dark background
                GL.Clear(ClearBufferMask.ColorBufferBit);

                GL.UseProgram(shaderProgram);

                // Set view matrix
                int viewMatrixLocation = GL.GetUniformLocation(shaderProgram, "viewMatrix");
                GL.UniformMatrix4(viewMatrixLocation, false, ref viewMatrix);

                int renderedCount = 0;

                // Use instanced rendering - batch processing to avoid single calls being too large
                if (circles.Count > 0)
                {
                    RenderInstancedShapes(circleVAO, circleIndices.Length, circles.Count);
                    renderedCount += circles.Count;
                }
                if (rectangles.Count > 0)
                {
                    RenderInstancedShapes(rectangleVAO, rectangleIndices.Length, rectangles.Count);
                    renderedCount += rectangles.Count;
                }
                if (polygons.Count > 0)
                {
                    RenderInstancedShapes(polygonVAO, polygonIndices.Length, polygons.Count);
                    renderedCount += polygons.Count;
                }

                renderTimer.Stop();

                // Performance statistics
                frameTimes.Enqueue(renderTimer.Elapsed.TotalMilliseconds);
                if (frameTimes.Count > 60)
                    frameTimes.Dequeue();

                frameCount++;

                // Reduce console output frequency to avoid UI blocking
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
                // Don't show message box to avoid further UI issues
            }
        }

        private void CheckOpenGLError(string context)
        {
            ErrorCode error;
            while ((error = GL.GetError()) != ErrorCode.NoError)
            {
                Debug.WriteLine($"OpenGL Error at {context}: {error}");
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
            // Generate in batches to avoid long blocking
            const int batchSize = 1000;
            const float worldSize = 6.0f; // World size for better distribution

            // Generate circles
            for (int i = 0; i < SHAPES_PER_TYPE; i++)
            {
                circles.Add(new Shape
                {
                    Position = new Vector2(
                        (float)(random.NextDouble() * worldSize - worldSize / 2),
                        (float)(random.NextDouble() * worldSize - worldSize / 2)
                    ),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new Vector3(
                        (float)random.NextDouble(),
                        (float)random.NextDouble(),
                        (float)random.NextDouble()
                    ),
                    Scale = (float)(random.NextDouble() * 0.015 + 0.005)
                });

                // Yield CPU time after each batch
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
                    Position = new Vector2(
                        (float)(random.NextDouble() * worldSize - worldSize / 2),
                        (float)(random.NextDouble() * worldSize - worldSize / 2)
                    ),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new Vector3(
                        (float)random.NextDouble(),
                        (float)random.NextDouble(),
                        (float)random.NextDouble()
                    ),
                    Scale = (float)(random.NextDouble() * 0.015 + 0.005)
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
                    Position = new Vector2(
                        (float)(random.NextDouble() * worldSize - worldSize / 2),
                        (float)(random.NextDouble() * worldSize - worldSize / 2)
                    ),
                    Rotation = (float)(random.NextDouble() * Math.PI * 2),
                    Color = new Vector3(
                        (float)random.NextDouble(),
                        (float)random.NextDouble(),
                        (float)random.NextDouble()
                    ),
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
            // Create circle vertices (simplified version for better performance)
            int segments = 12; // Reduce segments for better performance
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

            // Create rectangle vertices
            rectangleVertices = new float[]
            {
                -1.0f, -1.0f,
                 1.0f, -1.0f,
                 1.0f,  1.0f,
                -1.0f,  1.0f
            };
            rectangleIndices = new uint[] { 0, 1, 2, 2, 3, 0 };

            // Create hexagon vertices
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
            // Prepare circle instance data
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

            // Prepare rectangle instance data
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

            // Prepare polygon instance data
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
                Debug.WriteLine($"Buffer setup error: {ex.Message}");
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

            // Set geometry vertex data
            GL.BindBuffer(BufferTarget.ArrayBuffer, VBO);
            GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * sizeof(float), vertices, BufferUsageHint.StaticDraw);

            // Set index data
            GL.BindBuffer(BufferTarget.ElementArrayBuffer, EBO);
            GL.BufferData(BufferTarget.ElementArrayBuffer, indices.Length * sizeof(uint), indices, BufferUsageHint.StaticDraw);

            // Set vertex position attribute
            GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), IntPtr.Zero);
            GL.EnableVertexAttribArray(0);

            // Set instance data
            GL.BindBuffer(BufferTarget.ArrayBuffer, instanceVBO);
            GL.BufferData(BufferTarget.ArrayBuffer, instanceData.Length * sizeof(float), instanceData, BufferUsageHint.StaticDraw);

            // Instance position
            GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 7 * sizeof(float), IntPtr.Zero);
            GL.EnableVertexAttribArray(1);
            GL.VertexAttribDivisor(1, 1);

            // Instance rotation
            GL.VertexAttribPointer(2, 1, VertexAttribPointerType.Float, false, 7 * sizeof(float), (IntPtr)(2 * sizeof(float)));
            GL.EnableVertexAttribArray(2);
            GL.VertexAttribDivisor(2, 1);

            // Instance color
            GL.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false, 7 * sizeof(float), (IntPtr)(3 * sizeof(float)));
            GL.EnableVertexAttribArray(3);
            GL.VertexAttribDivisor(3, 1);

            // Instance scale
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

            try
            {
                // Clean up OpenGL resources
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
                    Debug.WriteLine("\n=== Final Rendering Performance Statistics ===");
                    Debug.WriteLine($"Total shapes: {(dataReady ? SHAPES_PER_TYPE * 3 : 0):N0}");
                    Debug.WriteLine($"Average frame time: {avgTime:F2}ms");
                    Debug.WriteLine($"Average FPS: {avgFps:F1}");
                    Debug.WriteLine($"Shapes rendered per second: {(dataReady ? SHAPES_PER_TYPE * 3 * avgFps : 0):F0}");
                    Debug.WriteLine("Using instanced rendering optimization with OpenGL");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Cleanup error: {ex.Message}");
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