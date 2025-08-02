using System;
using System.Collections.Generic;
using System.Linq;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

public class Shape2D
{
    public Vector2 Position;
    public float Rotation;
    public Vector3 Color;
    public float Scale;
    public int Type; // 0=圆形, 1=矩形, 2=多边形
}

public class OpenTKRenderer
{
    private int shaderProgram;
    private int circleVAO, circleVBO, circleEBO;
    private int rectangleVAO, rectangleVBO, rectangleEBO;
    private int polygonVAO, polygonVBO, polygonEBO;

    private List<Shape2D> shapes = new List<Shape2D>();
    private Random random = new Random();

    // 顶点数据
    private float[] circleVertices;
    private uint[] circleIndices;
    private float[] rectangleVertices;
    private uint[] rectangleIndices;
    private float[] polygonVertices;
    private uint[] polygonIndices;

    public bool ShowStats { get; set; } = true;

    public void Initialize()
    {
        // 检查OpenGL上下文
        try
        {
            string version = GL.GetString(StringName.Version);
            System.Diagnostics.Debug.WriteLine($"OpenGL Version: {version}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"OpenGL context error: {ex.Message}");
            return;
        }

        GL.ClearColor(0.1f, 0.1f, 0.1f, 1.0f);
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

        CreateShader();
        CreateGeometry();
        GenerateShapes();
        SetupBuffers();

        // 检查初始化后的错误
        ErrorCode error = GL.GetError();
        if (error != ErrorCode.NoError)
        {
            System.Diagnostics.Debug.WriteLine($"OpenGL Error after Initialize: {error}");
        }
    }

    private void CreateShader()
    {
        string vertexShaderSource = @"#version 330 core
layout (location = 0) in vec2 aPosition;
uniform mat4 transform;
uniform vec3 color;
out vec3 fragColor;
void main()
{
    gl_Position = transform * vec4(aPosition, 0.0, 1.0);
    fragColor = color;
}";

        string fragmentShaderSource = @"#version 330 core
in vec3 fragColor;
out vec4 FragColor;
void main()
{
    FragColor = vec4(fragColor, 1.0);
}";

        int vertexShader = GL.CreateShader(ShaderType.VertexShader);
        GL.ShaderSource(vertexShader, vertexShaderSource);
        GL.CompileShader(vertexShader);

        // 检查编译错误
        GL.GetShader(vertexShader, ShaderParameter.CompileStatus, out int success);
        if (success == 0)
        {
            string infoLog = GL.GetShaderInfoLog(vertexShader);
            System.Diagnostics.Debug.WriteLine($"Vertex shader compilation failed: {infoLog}");
        }

        int fragmentShader = GL.CreateShader(ShaderType.FragmentShader);
        GL.ShaderSource(fragmentShader, fragmentShaderSource);
        GL.CompileShader(fragmentShader);

        // 检查编译错误
        GL.GetShader(fragmentShader, ShaderParameter.CompileStatus, out success);
        if (success == 0)
        {
            string infoLog = GL.GetShaderInfoLog(fragmentShader);
            System.Diagnostics.Debug.WriteLine($"Fragment shader compilation failed: {infoLog}");
        }

        shaderProgram = GL.CreateProgram();
        GL.AttachShader(shaderProgram, vertexShader);
        GL.AttachShader(shaderProgram, fragmentShader);
        GL.LinkProgram(shaderProgram);

        // 检查链接错误
        GL.GetProgram(shaderProgram, GetProgramParameterName.LinkStatus, out success);
        if (success == 0)
        {
            string infoLog = GL.GetProgramInfoLog(shaderProgram);
            System.Diagnostics.Debug.WriteLine($"Shader program linking failed: {infoLog}");
        }

        GL.DeleteShader(vertexShader);
        GL.DeleteShader(fragmentShader);
    }

    private void CreateGeometry()
    {
        CreateCircleVertices();
        CreateRectangleVertices();
        CreatePolygonVertices();
    }

    private void CreateCircleVertices()
    {
        int segments = 16;
        List<float> vertices = new List<float>();
        List<uint> indices = new List<uint>();

        // 中心点
        vertices.AddRange(new float[] { 0.0f, 0.0f });

        // 圆周上的点
        for (int i = 0; i <= segments; i++)
        {
            float angle = (float)(i * 2 * Math.PI / segments);
            vertices.AddRange(new float[] {
                (float)Math.Cos(angle),
                (float)Math.Sin(angle)
            });
        }

        // 三角形索引
        for (uint i = 1; i <= segments; i++)
        {
            indices.AddRange(new uint[] { 0, i, (i % (uint)segments) + 1 });
        }

        circleVertices = vertices.ToArray();
        circleIndices = indices.ToArray();
    }

    private void CreateRectangleVertices()
    {
        rectangleVertices = new float[]
        {
            -1.0f, -1.0f,
             1.0f, -1.0f,
             1.0f,  1.0f,
            -1.0f,  1.0f
        };

        rectangleIndices = new uint[]
        {
            0, 1, 2,
            2, 3, 0
        };
    }

    private void CreatePolygonVertices()
    {
        int sides = 6;
        List<float> vertices = new List<float>();
        List<uint> indices = new List<uint>();

        // 中心点
        vertices.AddRange(new float[] { 0.0f, 0.0f });

        // 多边形顶点
        for (int i = 0; i < sides; i++)
        {
            float angle = (float)(i * 2 * Math.PI / sides);
            vertices.AddRange(new float[] {
                (float)Math.Cos(angle),
                (float)Math.Sin(angle)
            });
        }

        // 三角形索引
        for (uint i = 1; i < sides; i++)
        {
            indices.AddRange(new uint[] { 0, i, i + 1 });
        }
        indices.AddRange(new uint[] { 0, (uint)sides, 1 });

        polygonVertices = vertices.ToArray();
        polygonIndices = indices.ToArray();
    }

    private void SetupBuffers()
    {
        // 圆形缓冲区
        circleVAO = GL.GenVertexArray();
        circleVBO = GL.GenBuffer();
        circleEBO = GL.GenBuffer();

        GL.BindVertexArray(circleVAO);
        GL.BindBuffer(BufferTarget.ArrayBuffer, circleVBO);
        GL.BufferData(BufferTarget.ArrayBuffer, circleVertices.Length * sizeof(float), circleVertices, BufferUsageHint.StaticDraw);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, circleEBO);
        GL.BufferData(BufferTarget.ElementArrayBuffer, circleIndices.Length * sizeof(uint), circleIndices, BufferUsageHint.StaticDraw);
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), 0);
        GL.EnableVertexAttribArray(0);

        // 矩形缓冲区
        rectangleVAO = GL.GenVertexArray();
        rectangleVBO = GL.GenBuffer();
        rectangleEBO = GL.GenBuffer();

        GL.BindVertexArray(rectangleVAO);
        GL.BindBuffer(BufferTarget.ArrayBuffer, rectangleVBO);
        GL.BufferData(BufferTarget.ArrayBuffer, rectangleVertices.Length * sizeof(float), rectangleVertices, BufferUsageHint.StaticDraw);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, rectangleEBO);
        GL.BufferData(BufferTarget.ElementArrayBuffer, rectangleIndices.Length * sizeof(uint), rectangleIndices, BufferUsageHint.StaticDraw);
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), 0);
        GL.EnableVertexAttribArray(0);

        // 多边形缓冲区
        polygonVAO = GL.GenVertexArray();
        polygonVBO = GL.GenBuffer();
        polygonEBO = GL.GenBuffer();

        GL.BindVertexArray(polygonVAO);
        GL.BindBuffer(BufferTarget.ArrayBuffer, polygonVBO);
        GL.BufferData(BufferTarget.ArrayBuffer, polygonVertices.Length * sizeof(float), polygonVertices, BufferUsageHint.StaticDraw);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, polygonEBO);
        GL.BufferData(BufferTarget.ElementArrayBuffer, polygonIndices.Length * sizeof(uint), polygonIndices, BufferUsageHint.StaticDraw);
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), 0);
        GL.EnableVertexAttribArray(0);

        GL.BindVertexArray(0);
    }

    private void GenerateShapes()
    {
        shapes.Clear();

        // 生成30000个图形
        for (int i = 0; i < 30000; i++)
        {
            int type = i / 10000; // 每种类型10000个

            shapes.Add(new Shape2D
            {
                Position = new Vector2(
                    (float)(random.NextDouble() * 4 - 2),
                    (float)(random.NextDouble() * 4 - 2)
                ),
                Rotation = (float)(random.NextDouble() * Math.PI * 2),
                Color = GenerateColorByType(type, i % 10000),
                Scale = (float)(random.NextDouble() * 0.02 + 0.01), // 调小一些，让形状更清晰
                Type = type
            });
        }

        System.Diagnostics.Debug.WriteLine($"Generated {shapes.Count} shapes");
    }

    private Vector3 GenerateColorByType(int type, int index)
    {
        switch (type)
        {
            case 0: // 圆形 - 暖色调
                return HSVtoRGB((float)(index % 1000) / 1000.0f * 60.0f, 0.8f, 0.9f);
            case 1: // 矩形 - 冷色调
                return HSVtoRGB(180.0f + (float)(index % 1000) / 1000.0f * 120.0f, 0.7f, 0.8f);
            case 2: // 多边形 - 绿色系
                return HSVtoRGB(90.0f + (float)(index % 1000) / 1000.0f * 60.0f, 0.6f, 0.85f);
            default:
                return new Vector3(0.5f, 0.5f, 0.5f);
        }
    }

    private Vector3 HSVtoRGB(float hue, float saturation, float value)
    {
        float c = value * saturation;
        float x = c * (1 - Math.Abs((hue / 60.0f) % 2 - 1));
        float m = value - c;

        Vector3 rgb = Vector3.Zero;

        if (hue >= 0 && hue < 60)
            rgb = new Vector3(c, x, 0);
        else if (hue >= 60 && hue < 120)
            rgb = new Vector3(x, c, 0);
        else if (hue >= 120 && hue < 180)
            rgb = new Vector3(0, c, x);
        else if (hue >= 180 && hue < 240)
            rgb = new Vector3(0, x, c);
        else if (hue >= 240 && hue < 300)
            rgb = new Vector3(x, 0, c);
        else if (hue >= 300 && hue < 360)
            rgb = new Vector3(c, 0, x);

        return new Vector3(rgb.X + m, rgb.Y + m, rgb.Z + m);
    }

    public void Render(float zoom, Vector2 pan)
    {
        try
        {
            // 获取当前viewport
            //GL.GetInteger(GetPName.ViewportWidth, out int width);
            //GL.GetInteger(GetPName.ViewportHeight, out int height);

            //if (width <= 0 || height <= 0)
            //{
            //    // 如果viewport无效，跳过渲染
            //    return;
            //}

            GL.Clear(ClearBufferMask.ColorBufferBit);
            GL.UseProgram(shaderProgram);

            // 创建投影矩阵
            float aspect = (float)800 / 450;
            Matrix4 projectionMatrix = Matrix4.CreateOrthographic(2.0f * aspect, 2.0f, -1.0f, 1.0f);

            // 创建视图变换矩阵
            Matrix4 viewMatrix = Matrix4.CreateScale(zoom) * Matrix4.CreateTranslation(-pan.X, -pan.Y, 0);
            Matrix4 viewProjectionMatrix = viewMatrix * projectionMatrix;

            int transformLocation = GL.GetUniformLocation(shaderProgram, "transform");
            int colorLocation = GL.GetUniformLocation(shaderProgram, "color");

            if (transformLocation == -1 || colorLocation == -1)
            {
                System.Diagnostics.Debug.WriteLine("Uniform locations not found");
                return;
            }

            // 按类型分组渲染
            RenderShapesByType(0, circleVAO, circleIndices.Length, viewProjectionMatrix, transformLocation, colorLocation);
            RenderShapesByType(1, rectangleVAO, rectangleIndices.Length, viewProjectionMatrix, transformLocation, colorLocation);
            RenderShapesByType(2, polygonVAO, polygonIndices.Length, viewProjectionMatrix, transformLocation, colorLocation);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Render error: {ex.Message}");
        }
    }

    private void RenderShapesByType(int type, int vao, int indexCount, Matrix4 viewProjectionMatrix, int transformLocation, int colorLocation)
    {
        GL.BindVertexArray(vao);

        int renderedCount = 0;
        foreach (var shape in shapes)
        {
            if (shape.Type != type) continue;

            Matrix4 modelMatrix = Matrix4.CreateScale(shape.Scale) *
                                 Matrix4.CreateRotationZ(shape.Rotation) *
                                 Matrix4.CreateTranslation(shape.Position.X, shape.Position.Y, 0);

            Matrix4 mvp = modelMatrix * viewProjectionMatrix;

            GL.UniformMatrix4(transformLocation, false, ref mvp);
            GL.Uniform3(colorLocation, shape.Color);

            GL.DrawElements(PrimitiveType.Triangles, indexCount, DrawElementsType.UnsignedInt, 0);
            renderedCount++;
        }

        if (type == 0) // 只为第一种类型输出调试信息
        {
            System.Diagnostics.Debug.WriteLine($"Rendered {renderedCount} shapes of type {type}");
        }

        GL.BindVertexArray(0);
    }
}