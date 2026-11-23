using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WegMotor.Domain;

namespace WegMotor
{
    public enum MotorCut { Assembly, Longitudinal, Radial }

    public sealed class MotorAssembly
    {
        public sealed class Part
        {
            public string Name, Description;
            public Transform Node;
            public Vector3 Rest, Explode;
            public readonly List<Renderer> Renderers = new List<Renderer>();
        }

        readonly List<Part> parts = new List<Part>();
        readonly Dictionary<Collider, Part> hits = new Dictionary<Collider, Part>();
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        readonly RaycastHit[] rayHits = new RaycastHit[48];
        readonly Shader shader = Resources.Load<Shader>("Render/MotorSurface");
        Transform rotor;
        Part housing;
        public GameObject Root { get; }
        public Transform Body { get; }
        public IReadOnlyList<Part> Parts => parts;
        public MotorCut Cut { get; set; } = MotorCut.Longitudinal;
        public float Explosion { get; set; }
        public Part Selection { get; private set; }

        public MotorAssembly(MotorProfile profile)
        {
            Root = new GameObject("Motor | " + profile.name);
            Body = Child(Root.transform, "Seção do motor");
            Body.localPosition = Vector3.up * ((float)profile.radiusM * 1.26f);
            Body.localScale = new Vector3((float)profile.radiusM, (float)profile.radiusM, (float)profile.bodyLengthM * 0.5f);

            var blue = Material("Carcaça", 0x266695);
            var darkBlue = Material("Aletas", 0x173e62);
            var steel = Material("Aço laminado", 0x818ea4);
            var darkSteel = Material("Aço escuro", 0x455467);
            var shaft = Material("Eixo usinado", 0xc0ccd6);
            var copper = Material("Fase A / Principal", 0xe9934b);
            var amber = Material("Fase B / Auxiliar", 0xefd171);
            var teal = Material("Fase C", 0x63d4bf);
            var black = Material("Ventilação", 0x283c4b);
            Material("Carcaça translúcida", 0x266695, 0.22f);

            housing = Group("Carcaça", "Sustenta e protege o conjunto. As aletas favorecem a troca de calor.", new Vector3(0, 0.4f, 0));
            Ring(housing, 0.87f, 0.97f, 1, 0, blue);
            for (int i = 0; i < 12; i++)
            {
                float angle = i * 30 * Mathf.Deg2Rad;
                Box(housing, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.99f,
                    new Vector3(0.14f, 0.075f, 1.75f), darkBlue, Quaternion.Euler(0, 0, i * 30));
            }
            foreach (float x in new[] { -0.63f, 0.63f })
                Box(housing, new Vector3(x, -1.11f, 0), new Vector3(0.46f, 0.25f, 1.45f), blue);
            var stator = Group("Núcleo do estator", "Coroa de chapas laminadas com ranhuras para os enrolamentos.", new Vector3(0, 0, 0.48f));
            Ring(stator, 0.69f, 0.85f, 0.79f, 0, steel);
            for (int i = 0; i < 12; i++) Ring(stator, 0.685f, 0.855f, 0.006f, -0.72f + i * 0.13f, darkSteel);
            var a = Group(profile.kind == MotorKind.ThreePhase ? "Bobinas A" : "Enrolamento principal",
                "Corrente alternada. A distribuição espacial determina a contribuição desta bobina.", new Vector3(0, 0, 0.92f));
            var b = Group(profile.kind == MotorKind.ThreePhase ? "Bobinas B" : "Enrolamento auxiliar",
                "Corrente com defasagem elétrica em relação ao primeiro enrolamento.", new Vector3(0, 0, 0.94f));
            var c = profile.kind == MotorKind.ThreePhase ? Group("Bobinas C", "Terceiro enrolamento da alimentação trifásica.", new Vector3(0, 0, 0.96f)) : null;
            int windings = profile.kind == MotorKind.ThreePhase ? 3 : 2;
            for (int i = 0; i < 12; i++)
            {
                int index = i % windings;
                var winding = index == 0 ? a : index == 1 ? b : c;
                var coating = index == 0 ? copper : index == 1 ? amber : teal;
                float angle = i * 30 * Mathf.Deg2Rad;
                var axis = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle));
                var rotation = Quaternion.Euler(0, 0, i * 30);
                Box(winding, axis * 0.68f, new Vector3(0.12f, 0.104f, 1.78f), coating, rotation);
                for (int side = -1; side <= 1; side += 2)
                {
                    var turn = Ring(winding, 0.62f, 0.76f, 0.095f, side * 0.89f, coating, 23, 5);
                    turn.localRotation = Quaternion.Euler(0, 0, i * 30 - 11.5f);
                }
            }

            rotor = Child(Body, "Conjunto girante");
            var core = Group("Rotor em gaiola", "As barras condutoras são ligadas por anéis de curto-circuito. A rotação usa um modelo cinemático.", new Vector3(0, 0, -0.72f), rotor);
            Ring(core, 0.155f, 0.55f, 0.75f, 0, darkSteel);
            for (int i = 0; i < 16; i++)
            {
                float angle = i * Mathf.PI / 8;
                Box(core, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.55f,
                    new Vector3(0.055f, 0.046f, 1.52f), shaft, Quaternion.Euler(0, 0, 22.5f * i));
            }
            Ring(core, 0.48f, 0.562f, 0.034f, -0.76f, copper);
            Ring(core, 0.48f, 0.562f, 0.034f, 0.76f, copper);
            var axle = Group("Eixo", "Transmite movimento mecânico à carga.", new Vector3(0, 0, -1.45f), rotor);
            Ring(axle, 0, 0.15f, 1.7f, -0.12f, shaft);
            Box(axle, new Vector3(0, 0.15f, -1.56f), new Vector3(0.08f, 0.05f, 0.4f), copper);
            var end = Group("Mancais e rolamentos", "Suportam o eixo e permitem a rotação do rotor.", new Vector3(0, 0, -0.95f));
            Ring(end, 0.15f, 0.31f, 0.09f, -1.04f, shaft);
            Ring(end, 0.15f, 0.31f, 0.09f, 1.04f, shaft);
            Ring(end, 0.31f, 0.94f, 0.06f, 0.99f, blue);
            var fan = Group("Ventilador", "Acompanha o eixo e promove ventilação externa.", new Vector3(0, 0, 1.02f), rotor);
            Ring(fan, 0.15f, 0.28f, 0.085f, 1.19f, black);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                Box(fan, new Vector3(Mathf.Cos(angle) * 0.46f, Mathf.Sin(angle) * 0.46f, 1.21f),
                    new Vector3(0.48f, 0.09f, 0.16f), black, Quaternion.Euler(0, 0, i * 45 + 18));
            }
            var cover = Group("Tampa de ventilação", "Guarda do ventilador com passagem para o ar.", new Vector3(0, 0, 1.55f));
            Ring(cover, 0.77f, 0.96f, 0.17f, 1.25f, blue);
            for (int i = -4; i <= 4; i++)
                Box(cover, new Vector3(0, i * 0.15f, 1.43f), new Vector3(1.8f - Mathf.Abs(i) * 0.13f, 0.045f, 0.05f), darkBlue);
            var terminal = Group("Caixa de ligação", "Abriga os terminais dos condutores de alimentação.", new Vector3(0, 0.82f, 0.22f));
            Box(terminal, new Vector3(-0.3f, 1.0f, 0.28f), new Vector3(0.59f, 0.39f, 0.65f), blue);
            Box(terminal, new Vector3(-0.3f, 1.22f, 0.28f), new Vector3(0.64f, 0.06f, 0.7f), darkBlue);
            if (profile.kind == MotorKind.SinglePhase && profile.auxiliary != AuxiliaryCircuit.Off)
            {
                var capacitor = Group("Capacitor", "Influencia a defasagem do ramo auxiliar no modelo didático.", new Vector3(-0.65f, 0.45f));
                var cap = Ring(capacitor, 0, 0.16f, 0.32f, 0, amber);
                cap.localPosition = new Vector3(-0.94f, 0.55f, 0.36f);
                if (profile.auxiliary == AuxiliaryCircuit.StartOnly)
                {
                    var start = Group("Dispositivo de partida", "Abre o circuito auxiliar quando o limiar de rotação é atingido.", new Vector3(0, 0, 0.8f));
                    Ring(start, 0.15f, 0.29f, 0.07f, 1.09f, copper);
                }
            }
            foreach (var part in parts) BatchPart(part);
        }

        void BatchPart(Part part)
        {
            var byMaterial = new Dictionary<Material, List<Renderer>>();
            foreach (var renderer in part.Renderers)
            {
                var material = renderer.sharedMaterial;
                if (!byMaterial.TryGetValue(material, out var group))
                    byMaterial[material] = group = new List<Renderer>();
                group.Add(renderer);
            }
            foreach (var entry in byMaterial)
            {
                var renderers = entry.Value;
                if (renderers.Count < 2) continue;
                var geometry = new CombineInstance[renderers.Count];
                var worldToPart = part.Node.worldToLocalMatrix;
                bool readable = true;
                for (int i = 0; i < renderers.Count; i++)
                {
                    var renderer = renderers[i];
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    if (!mesh.isReadable) { readable = false; break; }
                    geometry[i].mesh = mesh;
                    geometry[i].transform = worldToPart * renderer.localToWorldMatrix;
                }
                if (!readable) continue;
                var combined = new Mesh { name = part.Name + " / " + entry.Key.name };
                combined.CombineMeshes(geometry);
                meshes.Add(combined);
                var node = Child(part.Node, entry.Key.name);
                node.gameObject.AddComponent<MeshFilter>().sharedMesh = combined;
                var batch = node.gameObject.AddComponent<MeshRenderer>();
                batch.sharedMaterial = entry.Key;
                batch.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var source in renderers)
                {
                    source.enabled = false;
                    part.Renderers.Remove(source);
                }
                part.Renderers.Add(batch);
            }
        }

        public void SetTransparency(bool active)
        {
            foreach (var renderer in housing.Renderers)
                renderer.sharedMaterial = materials[active ? "Carcaça translúcida" :
                    renderer.name == "Aletas" ? "Aletas" : "Carcaça"];
            Select(Selection);
        }

        public void Rotate(double radians)
        {
            rotor.localRotation = Quaternion.Euler(0, 0, (float)(radians * Mathf.Rad2Deg));
            foreach (var part in parts) part.Node.localPosition = part.Rest + Explosion * part.Explode;
            Shader.SetGlobalMatrix("_MotorWorldToLocal", Body.worldToLocalMatrix);
            Shader.SetGlobalFloat("_MotorCut", (float)Cut);
        }

        public Part Pick(Ray ray)
        {
            float nearest = float.MaxValue;
            int count = Physics.RaycastNonAlloc(ray, rayHits, 100);
            Part found = null;
            for (int i = 0; i < count; i++)
            {
                if (rayHits[i].distance >= nearest || !hits.TryGetValue(rayHits[i].collider, out var part)) continue;
                var p = Body.InverseTransformPoint(rayHits[i].point);
                if (Cut == MotorCut.Radial && p.z < -0.06f) continue;
                if (Cut == MotorCut.Longitudinal && p.x > -0.08f && p.y > -0.06f) continue;
                nearest = rayHits[i].distance;
                found = part;
            }
            Select(found);
            return found;
        }

        public void Select(Part part)
        {
            if (Selection != null)
                foreach (var renderer in Selection.Renderers) renderer.SetPropertyBlock(null);
            Selection = part;
            if (part == null) return;
            foreach (var renderer in part.Renderers)
            {
                Color original = renderer.sharedMaterial.GetColor("_BaseColor");
                var highlighted = Color.Lerp(original, new Color(0.35f, 0.93f, 1), 0.75f);
                highlighted.a = original.a;
                tint.SetColor("_BaseColor", highlighted);
                renderer.SetPropertyBlock(tint);
            }
        }

        public void Dispose()
        {
            Object.Destroy(Root);
            foreach (var mesh in meshes) Object.Destroy(mesh);
            foreach (var material in materials.Values) Object.Destroy(material);
        }

        Part Group(string name, string description, Vector3 explode, Transform parent = null)
        {
            var part = new Part { Name = name, Description = description, Node = Child(parent ? parent : Body, name), Explode = explode };
            parts.Add(part);
            return part;
        }

        Transform Ring(Part part, float inner, float outer, float half, float z, Material material, float arc = 360, int segments = 48)
        {
            Mesh mesh = ProceduralMeshes.Ring(inner, outer, half, arc, segments);
            meshes.Add(mesh);
            Transform node = Child(part.Node, material.name);
            node.localPosition = Vector3.forward * z;
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            var collider = node.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            Add(part, renderer, collider, material);
            return node;
        }

        void Box(Part part, Vector3 center, Vector3 size, Material material, Quaternion rotation = default)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = material.name;
            box.transform.SetParent(part.Node, false);
            box.transform.localPosition = center;
            box.transform.localRotation = rotation == default ? Quaternion.identity : rotation;
            box.transform.localScale = size;
            Add(part, box.GetComponent<Renderer>(), box.GetComponent<Collider>(), material);
        }

        void Add(Part part, Renderer renderer, Collider collider, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            part.Renderers.Add(renderer);
            hits.Add(collider, part);
        }

        Material Material(string name, int hex, float alpha = 1)
        {
            var value = new Material(shader) { name = name, enableInstancing = true };
            value.SetColor("_BaseColor", new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, (byte)(alpha * 255)));
            if (alpha < 1)
            {
                value.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                value.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                value.SetFloat("_ZWrite", 0);
                value.renderQueue = 2990;
            }
            materials.Add(name, value);
            return value;
        }

        internal static Transform Child(Transform parent, string name)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            return node;
        }
    }
}
