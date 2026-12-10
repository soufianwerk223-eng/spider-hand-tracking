using UnityEngine;

// Fixed strands and hand holds are independent of the wrist they were shot from.
internal sealed class SkylineClimbWeb
{
    const float Reach = .17f;
    const float LossGrace = .18f;
    const float MaxSpeed = 3.2f;
    sealed class Strand
    {
        public SkylineSilk Silk;
        public Vector3 Base, Axis;
        public float Length;
    }
    sealed class Hold
    {
        public int Strand = -1;
        public bool Ready;
        public float Gap, Pull;
        public Vector3 LastPalm, Grip;
        public Transform Marker;
    }

    readonly Strand[] strands = { new(), new() };
    readonly Hold[] holds = { new(), new() };
    public bool Active => IsHolding(0) || IsHolding(1);
    public bool HasLine(int i) => strands[i].Length > 0f;
    public bool IsHolding(int hand) => holds[hand].Strand >= 0;

    public SkylineClimbWeb(Material material, Mesh mesh, Material dotMaterial)
    {
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_Color", new Color(.32f, 1f, .60f));
        for (int i = 0; i < strands.Length; i++)
        {
            strands[i].Silk = SkylineSilk.Create("Climbable web " + i, material);
            var dot = SkylineGame.CreateMarker("Web grab " + i, mesh, dotMaterial);
            dot.GetComponent<Renderer>().SetPropertyBlock(tint);
            holds[i].Marker = dot.transform;
            dot.SetActive(false);
        }
    }

    public bool Cast(int i, Vector3 start, Vector3 aim, Vector3 body)
    {
        if (Active || !SkylineWeb.TryShotAnchor(start, aim, body, out var hit,false)) return false;
        Vector3 chord = hit.point - start;
        if (chord.sqrMagnitude < 4f) return false;
        var line = strands[i];
        line.Base = start;
        line.Axis = chord.normalized;
        line.Length = chord.magnitude;
        line.Silk.Begin(start);
        line.Silk.Catch(hit);
        line.Silk.Draw(start, hit.point, 0f, .45f);
        return true;
    }

    public bool FindGrip(Vector3 palm, float reach, out int index, out Vector3 point)
    {
        index = -1;
        point = default;
        float best = reach * reach;
        for (int i = 0; i < strands.Length; i++)
        {
            var line = strands[i];
            if (line.Length <= 0f) continue;
            float along = Mathf.Clamp(Vector3.Dot(palm - line.Base, line.Axis), 0f, line.Length - .18f);
            Vector3 nearest = line.Base + line.Axis * along;
            float distance = (nearest - palm).sqrMagnitude;
            if (distance > best) continue;
            best = distance;
            index = i;
            point = nearest;
        }
        return index >= 0;
    }

    public bool ReadHand(int hand, Vector3 palm, Vector3 localPalm, bool reliable, bool fist, bool allowed, float dt)
    {
        var h = holds[hand];
        h.Pull = 0f;
        h.Marker.gameObject.SetActive(false);
        if (!allowed) { Drop(h); return false; }
        if (!reliable)
        {
            h.Ready = false;
            h.Gap += dt;
            if (h.Gap >= LossGrace) Drop(h);
            return false;
        }
        if (h.Strand >= 0 && !fist) Drop(h);
        if (h.Strand >= 0)
        {
            Vector3 change = h.LastPalm - localPalm;
            if (h.Gap <= 0f && change.sqrMagnitude <= .035f && change.sqrMagnitude > .000002f)
            {
                h.Pull = Vector3.Dot(change, strands[h.Strand].Axis);
                h.LastPalm = localPalm;
            }
            else if (h.Gap > 0f || change.sqrMagnitude > .035f) h.LastPalm = localPalm;
            h.Gap = 0f;
            Show(h, h.Grip, .069f);
            return false;
        }

        h.Gap = 0f;
        bool near = FindGrip(palm, Reach, out int index, out var point);
        if (near) Show(h, point, .045f);
        if (!fist) { h.Ready = near; return false; }
        if (!near || !h.Ready) { h.Ready = false; return false; }
        h.Ready = false;
        h.Strand = index;
        h.LastPalm = localPalm;
        h.Grip = point;
        Show(h, point, .069f);
        return true;
    }

    static void Show(Hold h, Vector3 point, float scale)
    {
        h.Marker.position = point;
        h.Marker.localScale = Vector3.one * scale;
        h.Marker.gameObject.SetActive(true);
    }

    static void Drop(Hold h)
    {
        h.Strand = -1;
        h.Ready = false;
        h.Gap = h.Pull = 0f;
        h.Marker.gameObject.SetActive(false);
    }

    public void ReleaseGrips()
    {
        foreach (var h in holds) Drop(h);
    }

    public void Clear()
    {
        ReleaseGrips();
        foreach (var line in strands)
        {
            if (line.Length > 0f) line.Silk.Release();
            line.Length = 0f;
        }
    }

    public Vector3 Movement(Vector3 center, float dt)
    {
        Vector3 step = Vector3.zero;
        int count = 0;
        foreach (var h in holds)
        {
            if (h.Strand < 0) continue;
            var line = strands[h.Strand];
            float along = Vector3.Dot(center - line.Base, line.Axis);
            float pull = h.Pull * 1.12f;
            if (pull > 0f) pull = Mathf.Min(pull, Mathf.Max(0f, line.Length - .55f - along));
            else pull = Mathf.Max(pull, Mathf.Min(0f, -.75f - along));
            step += line.Axis * pull;
            h.Pull = 0f;
            count++;
        }
        return count == 0 ? Vector3.zero : Vector3.ClampMagnitude(step / count, MaxSpeed * dt);
    }

    // Desktop preview: grip near the hands with G, then use W/S to pull along the strand.
    public bool Desktop(bool held, bool pressed, Vector3 hand, float pull, float dt)
    {
        var h = holds[0];
        if (!held) { ReleaseGrips(); return false; }
        if (h.Strand < 0 && pressed && FindGrip(hand, .38f, out int index, out var point))
        {
            h.Strand = index;
            h.Grip = point;
            return true;
        }
        if (h.Strand >= 0) h.Pull = pull * dt * 2.45f;
        return false;
    }
}
