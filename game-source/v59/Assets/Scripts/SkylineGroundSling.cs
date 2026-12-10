using UnityEngine;

// A ground web stores charge. Only a deliberate release can spend it.
internal sealed class SkylineGroundSling
{
    const int City = 1 << 8;
    const float MinimumHold = .82f;
    const float FullHold = 1.65f;
    readonly SkylineSilk silk;
    RaycastHit anchor;
    Vector3 startDirection;
    float age, travel, held;
    bool caught;
    public bool Active { get; private set; }
    public bool Ready => Active && held >= MinimumHold;
    public float Charge => Mathf.Clamp01(held / FullHold);
    public RaycastHit Anchor => anchor;

    public SkylineGroundSling(string name, Material material) => silk = SkylineSilk.Create(name,material);

    public static bool TryTarget(Vector3 start, Vector3 aim, out RaycastHit ground)
    {
        ground = default;
        if (aim.y > -.24f) return false;
        if (!Physics.Raycast(start,aim.normalized,out ground,54f,City,QueryTriggerInteraction.Ignore)) return false;
        Vector3 size = ground.collider.bounds.size;
        return ground.normal.y > .72f && ground.distance > .75f && size.x > 2.5f && size.z > 2.5f;
    }

    public void Start(Vector3 wrist, RaycastHit ground, Vector3 facing)
    {
        anchor = ground;
        startDirection = Vector3.ProjectOnPlane(facing,Vector3.up).normalized;
        if (startDirection.sqrMagnitude < .01f) startDirection = Vector3.forward;
        age = held = 0f;
        travel = Mathf.Clamp(Vector3.Distance(wrist,ground.point)/145f,.045f,.28f);
        caught = false;
        Active = true;
        silk.Begin(wrist);
    }

    public bool Step(float dt, bool reliable, Vector3 feet)
    {
        if (!Active) return false;
        if ((anchor.point-feet).sqrMagnitude > 58f*58f) { Cancel(); return false; }
        age += dt;
        if (age < travel) return false;
        if (reliable) held = Mathf.Min(FullHold,held+dt);
        if (caught) return false;
        caught = true;
        silk.Catch(anchor);
        return true;
    }

    public void Draw(Vector3 wrist)
    {
        if (!Active) return;
        float reach = Mathf.Clamp01(age/travel);
        silk.Draw(wrist,Vector3.Lerp(wrist,anchor.point,reach),Mathf.Lerp(.30f,.02f,Charge),Charge);
    }

    public bool Release(Vector3 feet, Vector3 current, out Vector3 launch)
    {
        launch = current;
        bool ready = Ready;
        float strength = Mathf.InverseLerp(MinimumHold,FullHold,held);
        Cancel();
        if (!ready) return false;
        if (!BuildLaunch(feet,DirectionFrom(feet),strength,false,out var proposed)) return false;
        launch = proposed;
        return true;
    }

    Vector3 DirectionFrom(Vector3 feet)
    {
        Vector3 toward = Vector3.ProjectOnPlane(anchor.point-feet,Vector3.up);
        // Straight down still launches forward rather than choosing an unstable direction.
        return toward.sqrMagnitude > 1.6f*1.6f ? toward.normalized : startDirection;
    }

    internal bool TryPairLaunch(SkylineGroundSling other, Vector3 feet, Vector3 gaze, out Vector3 launch)
    {
        launch = Vector3.zero;
        if (!Ready || !other.Ready) return false;
        Vector3 middle = DirectionFrom(feet)+other.DirectionFrom(feet);
        if (middle.sqrMagnitude < .35f)
        {
            middle = Vector3.ProjectOnPlane(gaze,Vector3.up);
            if (middle.sqrMagnitude < .01f) middle = startDirection;
        }
        // Both strands store tension, but the weaker charge caps the combined launch.
        float strength = Mathf.InverseLerp(MinimumHold,FullHold,Mathf.Min(held,other.held));
        return BuildLaunch(feet,middle.normalized,strength,true,out launch);
    }

    static bool BuildLaunch(Vector3 feet, Vector3 forward, float strength, bool paired, out Vector3 launch)
    {
        launch = Vector3.zero;
        Vector3 lift = (forward+Vector3.up*.70f).normalized;
        Vector3 chest = feet+Vector3.up*1.0f;
        if (Physics.SphereCast(chest,.28f,lift,out _,2.4f,City,QueryTriggerInteraction.Ignore))
        {
            if (Physics.SphereCast(chest,.28f,Vector3.up,out _,2.4f,City,QueryTriggerInteraction.Ignore)) return false;
            forward = Vector3.zero;
        }
        float forwardSpeed = paired ? Mathf.Lerp(12f,19.5f,strength) : Mathf.Lerp(10f,17f,strength);
        float upwardSpeed = paired ? Mathf.Lerp(8.7f,12.0f,strength) : Mathf.Lerp(7f,10.5f,strength);
        launch = forward*forwardSpeed + Vector3.up*upwardSpeed;
        return true;
    }

    public void Cancel()
    {
        if (Active) silk.Release();
        Active = caught = false;
        age = held = 0f;
    }
}
