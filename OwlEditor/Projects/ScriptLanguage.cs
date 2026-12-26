namespace OwlEditor;

internal sealed record ScriptLanguage(string Name, string Extension, string Hint)
{
    internal static readonly ScriptLanguage Default = new("C#", ".cs", "Компоненты .NET с полным доступом к API движка.");
    internal static readonly ScriptLanguage[] All =
    [
        Default,
        new("Python", ".py", "Python 3.8+. Скрипты запускаются через python."),
        new("C++", ".cpp", "Компилятор C++17 · MSVC или G++."),
        new("C", ".c", "Компилятор C · MSVC или GCC."),
        new("Rust", ".rs", "Компилятор rustc и системный линковщик."),
        new("JavaScript", ".js", "Для запуска нужен Node.js."),
        new("TypeScript", ".ts", "Node.js 22.18+ со встроенным удалением типов."),
        new("Java", ".java", "Для сборки нужен JDK 17+, для запуска – Java 17+."),
        new("Go", ".go", "Компилятор Go. Один исполняемый файл на скрипт."),
        new("Lua", ".lua", "Интерпретатор Lua 5.4."),
    ];

    internal string? PlayerRuntime => Extension switch
    {
        ".py" => "Python 3.8+",
        ".js" or ".ts" => "Node.js 22.18+",
        ".lua" => "Lua 5.4",
        ".java" => "Java 17+",
        _ => null
    };

    internal static ScriptLanguage Find(string name) =>
        All.FirstOrDefault(language => language.Name == name)
            ?? throw new InvalidDataException("Неизвестный язык проекта: " + name);

    internal static ScriptLanguage? ForExtension(string extension) =>
        All.FirstOrDefault(language => string.Equals(extension, language.Extension, StringComparison.OrdinalIgnoreCase));

    internal const string FrameMarker = "PolarOwl:frame-v2";
    internal static bool UsesFrameApi(string? firstLine) =>
        firstLine?.Contains(FrameMarker, StringComparison.Ordinal) == true;

    internal static string NativeScript(string ns, string name, int speed, bool rotate = true) => $$"""
        using Engine.Project;

        namespace @{{ns}};

        public sealed class @{{name}} : GameScript
        {
            public @{{name}}() => Speed = {{speed}}f;

            protected override void Tick(ref ScriptFrame f)
            {
                {{(rotate ? "f.Angle += f.Speed * f.Dt;" : "// f.X += f.Horizontal * f.Speed * f.Dt;")}}
            }
        }
        """;

    // Must match the public ScriptFrame layout. All generated files are self-contained.
    private static readonly string[] Fields = (
        "id speed x y z angle scaleX scaleY scaleZ pitch roll state destroy red green blue alpha " +
        "dt time horizontal vertical mouseX mouseY mouseDown mousePressed jumpDown jumpPressed is3D first width height scroll"
    ).Split(' ');

    internal string NewScript(string name)
    {
        string names = string.Join(", ", Fields);
        string members = string.Join(", ", Fields.Select(field => "f." + field));
        string marker = (Extension switch { ".py" => "# ", ".lua" => "-- ", _ => "// " }) +
            FrameMarker + " | Keep this line. Edit tick below. Logs go to stderr.\n";
        string text = Extension switch
        {
            ".py" => $$"""
                import sys
                import struct

                class Frame:
                    __slots__ = "{{string.Join(" ", Fields)}}".split()

                def tick(f: Frame):
                    f.angle += f.speed * f.dt

                # Binary frame transport. No external packages required.
                wire = struct.Struct("<32f")
                source, target = sys.stdin.buffer, sys.stdout.buffer
                f = Frame()
                while header := source.read(4):
                    count, = struct.unpack("<I", header)
                    data = bytearray(source.read(wire.size * count))
                    if len(data) != wire.size * count:
                        break
                    for offset in range(0, len(data), wire.size):
                        ({{members}}) = wire.unpack_from(data, offset)
                        tick(f)
                        wire.pack_into(data, offset, {{members}})
                    target.write(header)
                    target.write(data)
                    target.flush()
                """,
            ".lua" => $$"""
                local function tick(f)
                    f.angle = f.angle + f.speed * f.dt
                end

                local input = arg[1] and assert(io.open(arg[1], "rb")) or io.stdin
                local output = arg[2] and assert(io.open(arg[2], "wb")) or io.stdout
                local format = "<" .. string.rep("f", 32)
                local records, f = {}, {}
                while true do
                    local header = input:read(4)
                    if not header then break end
                    local count = string.unpack("<I4", header)
                    local data = assert(input:read(count * 128))
                    for i = 1, count do
                        {{members}} = string.unpack(format, data, 1 + (i - 1) * 128)
                        tick(f)
                        records[i] = string.pack(format, {{members}})
                    end
                    output:write(header, table.concat(records, "", 1, count))
                    output:flush()
                end
                """,
            ".js" or ".ts" => $$"""
                {{(Extension == ".ts" ? "type Frame = { " + string.Join("; ", Fields.Select(field => field + ": number")) + " }" : "")}}
                function tick(f{{(Extension == ".ts" ? ": Frame" : "")}}) {
                    f.angle += f.speed * f.dt;
                }

                const f = Object.create(null);
                let bytes = Buffer.alloc(0);
                process.stdin.on("data", chunk => {
                    bytes = bytes.length ? Buffer.concat([bytes, chunk]) : chunk;
                    if (bytes.length < 4) return;
                    const size = 4 + bytes.readUInt32LE(0) * 128;
                    if (bytes.length < size) return;
                    if (bytes.byteOffset % 4) bytes = Buffer.from(bytes);
                    const values = new Float32Array(bytes.buffer, bytes.byteOffset + 4, (size - 4) / 4);
                    for (let p = 0; p < values.length; p += 32) {
                        {{string.Join("\n        ", Fields.Select((field,i) => $"f.{field} = values[p + {i}];"))}}
                        tick(f);
                        {{string.Join("\n        ", Fields.Take(17).Select((field,i) => $"values[p + {i}] = f.{field};"))}}
                    }
                    process.stdout.write(bytes.subarray(0, size));
                    bytes = bytes.subarray(size);
                });
                """,
            ".java" => $$"""
                import java.io.*;
                import java.nio.*;

                public class {{name}} {
                    public float {{names}};

                    static void tick({{name}} f) {
                        f.angle += f.speed * f.dt;
                    }

                    public static void main(String[] args) throws IOException {
                        var input = new DataInputStream(new BufferedInputStream(System.in));
                        var output = new DataOutputStream(new BufferedOutputStream(System.out));
                        var f = new {{name}}();
                        byte[] bytes = new byte[0];
                        while (true) {
                            int header;
                            try { header = input.readInt(); } catch (EOFException end) { return; }
                            int size = Math.multiplyExact(Integer.reverseBytes(header), 128);
                            if (bytes.length < size) bytes = new byte[size];
                            input.readFully(bytes, 0, size);
                            var data = ByteBuffer.wrap(bytes).order(ByteOrder.LITTLE_ENDIAN);
                            for (int p = 0; p < size; p += 128) {
                                {{string.Join("\n                ", Fields.Select(field => $"f.{field} = data.getFloat();"))}}
                                tick(f);
                                {{string.Join("\n                ", Fields.Take(17).Select((field, i) => $"data.putFloat(p + {i * 4}, f.{field});"))}}
                            }
                            output.writeInt(header);
                            output.write(bytes, 0, size);
                            output.flush();
                        }
                    }
                }
                """,
            ".c" or ".cpp" => $$"""
                #include <stdint.h>
                #include <stdio.h>
                #include <stdlib.h>
                #ifdef _WIN32
                #include <io.h>
                #include <fcntl.h>
                #endif

                typedef struct Frame {
                    float {{names}};
                } Frame;

                static void tick(Frame *f) {
                    f->angle += f->speed * f->dt;
                }

                int main(void) {
                #ifdef _WIN32
                    _setmode(_fileno(stdin), _O_BINARY);
                    _setmode(_fileno(stdout), _O_BINARY);
                #endif
                    Frame *frames = NULL;
                    uint32_t count, capacity = 0;
                    while (fread(&count, sizeof count, 1, stdin) == 1) {
                        if (count > capacity) {
                            if (count > SIZE_MAX / sizeof(Frame)) return 1;
                            Frame *next = (Frame*)realloc(frames, count * sizeof(Frame));
                            if (!next) return 1;
                            frames = next;
                            capacity = count;
                        }
                        if (fread(frames, sizeof(Frame), count, stdin) != count) break;
                        for (uint32_t i = 0; i < count; ++i) tick(&frames[i]);
                        fwrite(&count, sizeof count, 1, stdout);
                        fwrite(frames, sizeof(Frame), count, stdout);
                        fflush(stdout);
                    }
                    free(frames);
                    return 0;
                }
                """,
            ".go" => $$"""
                package main

                import (
                    "encoding/binary"
                    "io"
                    "math"
                    "os"
                )

                type Frame struct {
                    {{names}} float32
                }

                func tick(f *Frame) {
                    f.angle += f.speed * f.dt
                }

                func main() {
                    var header [4]byte
                    var data []byte
                    for {
                        if _, err := io.ReadFull(os.Stdin, header[:]); err != nil { return }
                        size := int(binary.LittleEndian.Uint32(header[:])) * 128
                        if cap(data) < size { data = make([]byte, size) }
                        data = data[:size]
                        if _, err := io.ReadFull(os.Stdin, data); err != nil { return }
                        for p := 0; p < size; p += 128 {
                            var f Frame
                            {{string.Join("\n            ", Fields.Select((field, i) => $"f.{field} = math.Float32frombits(binary.LittleEndian.Uint32(data[p+{i * 4}:]))"))}}
                            tick(&f)
                            {{string.Join("\n            ", Fields.Take(17).Select((field, i) => $"binary.LittleEndian.PutUint32(data[p+{i * 4}:], math.Float32bits(f.{field}))"))}}
                        }
                        os.Stdout.Write(header[:])
                        os.Stdout.Write(data)
                    }
                }
                """,
            ".rs" => $$"""
                use std::io::{self, Read, Write};

                #[allow(non_snake_case, dead_code)]
                struct Frame {
                    {{string.Join(", ", Fields.Select(field => field + ": f32"))}}
                }

                fn tick(f: &mut Frame) {
                    f.angle += f.speed * f.dt;
                }

                fn main() -> io::Result<()> {
                    let mut input = io::stdin().lock();
                    let mut output = io::BufWriter::new(io::stdout().lock());
                    let mut header = [0u8; 4];
                    let mut buffer = Vec::new();
                    while input.read_exact(&mut header).is_ok() {
                        buffer.resize(u32::from_le_bytes(header) as usize * 128, 0);
                        input.read_exact(&mut buffer)?;
                        for chunk in buffer.chunks_exact_mut(128) {
                            let mut values = chunk.chunks_exact(4)
                                .map(|b| f32::from_le_bytes(b.try_into().unwrap()));
                            let mut f = Frame {
                                {{string.Join(",\n                ", Fields.Select(field => field + ": values.next().unwrap()"))}}
                            };
                            tick(&mut f);
                            for (dst, value) in chunk.chunks_exact_mut(4).zip([{{string.Join(", ", Fields.Take(17).Select(field => "f." + field))}}]) {
                                dst.copy_from_slice(&value.to_le_bytes());
                            }
                        }
                        output.write_all(&header)?;
                        output.write_all(&buffer)?;
                        output.flush()?;
                    }
                    Ok(())
                }
                """,
            _ => throw new InvalidOperationException("Для C# используйте NativeScript.")
        };
        return marker + text;
    }
}
