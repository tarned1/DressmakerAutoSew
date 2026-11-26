using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DressmakerAutoSew
{
    public static class MlData
    {
        static float _maxZ;

        public static void Run()
        {
            Plugin.Log.LogInfo("MlData.Run was called");
            if (GameAccess.SceneIs("CuttingRoom"))
                LogFabric();
            else
                ExportCatalog();
        }

        // The cutting table's real fabric size, as the running game has it (scene values can differ from the code's).
        static void LogFabric()
        {
            var room = GameAccess.Find("CuttingRoom");
            var renderer = GameAccess.Member(room, "fabricRenderer") as Renderer;
            Plugin.Log.LogInfo("Fabric: fabricHeight " + GameAccess.Float(room, "fabricHeight", -1f)
                + ", maximumFabricLength " + GameAccess.Float(room, "maximumFabricLength", -1f)
                + ", drawn size " + (renderer != null ? renderer.bounds.size.ToString("F3") : "none"));
        }

        // Part 4: your catalog code, unchanged, now in its own method.
        static void LogCatalog()
        {
            object all = GameAccess.Static("GarmentComponent", "AllGarmentComponents");
            if (!(all is IEnumerable components))
            {
                Plugin.Log.LogWarning("Could not find the garment catalog!");
                return;
            }

            int count = 0;
            foreach (object component in components)
            {
                if (component == null)
                    continue;
                count++;

                string type = GameAccess.Member(component, "GarmentComponentTypeName") as string;
                string name = GameAccess.Member(component, "prettyName") as string;
                string id = component is UnityEngine.Object unity ? unity.name : "?" ;

                int variations = 0;
                int panels = 0;
                if (GameAccess.Member(component, "variations") is IList variationList)
                {
                    variations = variationList.Count;
                    foreach (object variation in variationList)
                    {
                        if (GameAccess.Member(variation, "panels") is IList panelList)
                            panels += panelList.Count;
                    }
                }
                
                Plugin.Log.LogInfo(type + " [" + id + "]: " + name + ", " + variations + " variations, " + panels + " panels");
            }
            
            Plugin.Log.LogInfo("Catalog: " + count + "  garment parts.");
        }

        // Part 5: the new sanity check.
        static void CheckGenerator()
        {
            object dress = GameAccess.Member(GameAccess.Instance("GameManager"), "activeDress");
            if (dress == null)
            {
                Plugin.Log.LogWarning("No active dress. Start a dress for an order first.");
                return;
            }
            if (!(GameAccess.Member(dress, "PanelPieces") is IEnumerable panels))
            {
                Plugin.Log.LogWarning("The dress has no pattern pieces.");
                return;
            }
            object measurements = GameAccess.Member(GameAccess.Member(dress, "state"), "measurements");
            if (measurements == null)
            {
                Plugin.Log.LogWarning("The dress has no measurements.");
                return;
            }

            var generate = AccessTools.Method(AccessTools.TypeByName("MeshHelpers"), "GeneratePatternMesh");
            if (generate == null)
            {
                Plugin.Log.LogWarning("Could not find MeshHelpers.GeneratePatternMesh.");
                return;
            }

            int tested = 0;
            int matched = 0;
            foreach (object panel in panels)
            {
                var real = GameAccess.Member(panel, "PatternMesh") as Mesh;
                object definition = GameAccess.Member(panel, "definition");
                object component = GameAccess.Member(panel, "garmentComponent");
                var source = GameAccess.Member(definition, "mannequinMesh") as Mesh;
                object type = GameAccess.Member(component, "type");
                if (real == null || source == null || type == null)
                    continue;

                var made = generate.Invoke(null, new object[] { source, measurements, type }) as Mesh;
                if (made == null)
                    continue;
                AddSeamAllowance(made);

                float difference = MaxDifference(real.vertices, made.vertices);
                tested++;
                if (difference < 0.0001f)
                    matched++;
                Plugin.Log.LogInfo(AutoPlace.NameOf(panel) + ": " + real.vertexCount + " vs "
                    + made.vertexCount + " points, max difference " + difference);

                UnityEngine.Object.Destroy(made);
            }

            Plugin.Log.LogInfo("Generator check: " + matched + " of " + tested + " pieces match.");
        }

        // part 6: writes every piece of every garment part to BepInEx/ml-catalog.json, generated at the current client's measurements.
        static void ExportCatalog()
        {
            object dress = GameAccess.Member(GameAccess.Instance("GameManager"), "activeDress");
            object measurements = GameAccess.Member(GameAccess.Member(dress, "state"), "measurements");
            if (measurements == null)
            {
                Plugin.Log.LogWarning("Export: start a dress for  an order first. the export uses that cleint's measurements.");
                return;
            }

            var generate = AccessTools.Method(AccessTools.TypeByName("MeshHelpers"), "GeneratePatternMesh");
            if (generate == null || !(GameAccess.Static("GarmentComponent", "AllGarmentComponents") is IEnumerable components))
            {
                Plugin.Log.LogWarning("Export: couldn't find the generator or the catalog.");
                return;
            }

            _maxZ = 0f;
            int pieceCount = 0;
            int failed = 0;
            var parts = new List<string>();
            foreach (object component in components)
            {
                if (component == null)
                    continue;
                object type = GameAccess.Member(component, "type");

                var variants = new List<string>();
                if (GameAccess.Member(component, "variations") is IList variationList)
                    foreach (object variation in variationList)
                    {
                       var pieces = new List<string>();

                        if (GameAccess.Member(variation, "panels") is IList definitions)
                           foreach (object definition in definitions)
                           {
                                string piece = PieceJson(generate, definition, measurements, type);
                                if (piece == null)
                                    failed++;
                                else
                                    pieces.Add(piece);
                            }
                        pieceCount += pieces.Count;
                        variants.Add("[" + string.Join(",", pieces) + "]");
                    }

                string id = component is UnityEngine.Object unity ? unity.name : "" ;
                parts.Add("{\"id\":" + Text(id) 
                            + ",\"type\":" + Text(GameAccess.Member(component, "GarmentComponentTypeName") as string) 
                            + ",\"name\":" + Text(GameAccess.Member(component, "prettyName") as string) 
                            + ",\"variants\":[" + string.Join(",", variants) + "]}");
            }

            string json = "{\"measurements\":{"
                + "\"bust\":" + Num(GameAccess.Float(measurements, "bust", 0f))
                + ",\"waist\":" + Num(GameAccess.Float(measurements, "waist", 0f))
                + ",\"hips\":" + Num(GameAccess.Float(measurements, "hips", 0f))
                + "},\"parts\":[" + string.Join(",", parts) + "]}";

            string path = Path.Combine(BepInEx.Paths.BepInExRootPath, "ml-catalog.json");
            File.WriteAllText(path, json);
            Plugin.Log.LogInfo("Export: " + parts.Count + " parts, " + pieceCount + " pieces, " + failed
                + " failed, largest z " + _maxZ + ". Written to " + path);
        }

        // One piece as JSON: name, bias, grain, and its generated flat shape (points x,y and triangles).
        // Returns null if the piece can't be generated.
        static string PieceJson(MethodInfo generate, object definition, object measurements, object type)
        {
            var source = GameAccess.Member(definition, "mannequinMesh") as Mesh;
            if (source == null || type == null)
                return null;

            Vector3[] vertices;
            int[] triangles;
            try
            {
                var made = generate.Invoke(null, new object[] { source, measurements, type }) as Mesh;
                if (made == null)
                    return null;
                AddSeamAllowance(made);
                vertices = made.vertices;
                triangles = made.triangles;
                UnityEngine.Object.Destroy(made);
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning("Export: " + GameAccess.Member(definition, "prettyName") + " failed: "
                    + (ex.InnerException ?? ex).Message);
                return null;
            }

            var points = new List<string>();
            foreach (Vector3 vertex in vertices)
            {
                points.Add(Num(vertex.x));
                points.Add(Num(vertex.y));
                _maxZ = Mathf.Max(_maxZ, Mathf.Abs(vertex.z));
            }
            var corners = new List<string>();
            foreach (int index in triangles)
                corners.Add(index.ToString(CultureInfo.InvariantCulture));

            Vector3 grain = GameAccess.Member(definition, "grainDirection") is Vector3 g ? g : Vector3.zero;
            return "{\"name\":" + Text(GameAccess.Member(definition, "prettyName") as string)
                + ",\"bias\":" + (GameAccess.Bool(definition, "isBiasCut") ? "true" : "false")
                + ",\"grain\":[" + Num(grain.x) + "," + Num(grain.y) + "," + Num(grain.z) + "]"
                + ",\"points\":[" + string.Join(",", points) + "]"
                + ",\"triangles\":[" + string.Join(",", corners) + "]}";
        }

        // A number as JSON text: always a dot as the decimal point, and enough digits to read back exactly.
        static string Num(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        // A text as JSON text: in quotes, with quotes and backslashes inside it escaped.
        static string Text(string value)
        {
            return "\"" + (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
        
        // Adds the seam allowance strip around a generated piece, the same way the game does
        // in PatternPanel.CreatePatternAddons.
        static void AddSeamAllowance(Mesh mesh)
        {
            var edgeHelpers = AccessTools.TypeByName("EdgeHelpers");
            object edges = AccessTools.Method(edgeHelpers, "GetEdges").Invoke(null, new object[] { mesh.triangles });
            object outline = AccessTools.Method(edgeHelpers, "FindBoundary").Invoke(null, new object[] { edges });
            object ordered = AccessTools.Method(edgeHelpers, "SortEdges").Invoke(null, new object[] { outline, mesh.vertices });
            AccessTools.Method(AccessTools.TypeByName("MeshHelpers"), "ExtendMeshWithSeamAllowance")
                .Invoke(null, new object[] { mesh, ordered });
        }

        // Largest distance between matching points of two shapes. 0 means identical.
        static float MaxDifference(Vector3[] a, Vector3[] b)
        {
            if (a.Length != b.Length)
                return float.PositiveInfinity;
            float max = 0f;
            for (int i = 0; i < a.Length; i++)
                max = Mathf.Max(max, Vector3.Distance(a[i], b[i]));
            return max;
        }
    }
}