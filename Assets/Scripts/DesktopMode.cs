using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Keyboard and mouse controls. Used when there is no headset, or when the player picks
// "Keyboard and mouse" in the lobby. GameFlow adds it (begin) and removes it (end).
//
//   Mouse            look around
//   W A S D          move (hold Shift to run)
//   Space            jump (hold it to jump again the moment you land)
//   Left click       click menus, press buttons, talk to aliens, grab (hold)
//   Right click      throw what you are holding
//   N                wrist menu
//   Esc              free the mouse cursor (click the game to capture it again)
//
// Movement works like the Source engine (Half-Life 2, Counter-Strike): on the ground
// the speed builds up fast and friction stops you fast; in the air you can not speed
// up much in the direction you already move, but you can steer by holding A or D
// while turning the mouse the same way (air strafing). Jumping again the moment you
// land skips the ground friction, so speed gained in the air is kept (bunny hopping).
//
// The right controller is held invisibly in front of the camera and points at what is
// under the crosshair, so its ray and grab work as usual. Its model and ray line are
// hidden; the crosshair is enough on a monitor.
public class DesktopMode : MonoBehaviour
{
    public float look_speed = 0.12f;
    public bool force_active = false;      // used by AutoTest, which has no real mouse lock

    // Movement numbers, in metres and seconds.
    const float GROUND_ACCEL = 10.0f;      // how fast speed builds up on the ground
    const float AIR_ACCEL = 12.0f;         // the same in the air
    const float AIR_WISH_CAP = 0.6f;       // most speed added along the move direction in the air
    const float FRICTION = 6.0f;
    const float STOP_SPEED = 1.0f;         // below this, friction acts as if at this speed

    GameFlow flow;
    Transform cam;
    Transform right_hand;
    Transform left_hand;
    NearFarInteractor right_interactor;
    CharacterController body;
    float pitch = 0.0f;
    Rigidbody throw_body;
    int throw_frames = 0;
    bool wait_for_release = false;
    UnityEngine.XR.Interaction.Toolkit.Inputs.XRTransformStabilizer[] stabilizers;
    GameObject crosshair;

    // Everything begin() switches off, so end() can switch it back on.
    List<Behaviour> turned_off = new List<Behaviour>();
    List<GameObject> hidden_objects = new List<GameObject>();
    List<Renderer> hidden_renderers = new List<Renderer>();

    Vector3 velocity;                      // across the ground
    float vertical = 0.0f;                 // up and down
    Vector3 last_position;
    bool was_grounded = true;
    RaycastHit[] aim_hits = new RaycastHit[16];

    public void begin(GameFlow game_flow)
    {
        flow = game_flow;
        cam = flow.head.transform;
        Transform offset = flow.origin.CameraFloorOffsetObject.transform;
        right_hand = offset.Find("Right Controller");
        left_hand = offset.Find("Left Controller");
        right_interactor = right_hand.GetComponentInChildren<NearFarInteractor>(true);
        body = flow.origin.GetComponent<CharacterController>();

        // Nothing is tracked, so stop the tracking components from moving things.
        foreach (TrackedPoseDriver d in flow.origin.GetComponentsInChildren<TrackedPoseDriver>(true))
        {
            switch_off(d);
        }
        // The modality manager hides the controllers when no real controller is
        // tracked. Here they are driven by this script, so keep them.
        foreach (UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager m in flow.origin.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager>(true))
        {
            switch_off(m);
        }
        // The ray normally starts from a smoothed copy of the hand pose. Smoothing only
        // makes the ray lag behind the mouse, so the copy just follows the hand here.
        stabilizers = flow.origin.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Inputs.XRTransformStabilizer>(true);
        foreach (UnityEngine.XR.Interaction.Toolkit.Inputs.XRTransformStabilizer st in stabilizers)
        {
            switch_off(st);
        }
        // This script moves the body, so the XR gravity must not move it as well.
        switch_off(flow.gravity_provider);
        // Only the right hand points and clicks. The left hand keeps the wrist menu.
        foreach (XRBaseInteractor i in left_hand.GetComponentsInChildren<XRBaseInteractor>(true))
        {
            if (i.gameObject.activeSelf)
            {
                i.gameObject.SetActive(false);
                hidden_objects.Add(i.gameObject);
            }
        }
        // Hide the controller models. (Ray lines are hidden by GameFlow.)
        foreach (Transform hand in new Transform[] { right_hand, left_hand })
        {
            foreach (Renderer r in hand.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is LineRenderer) && !r.forceRenderingOff)
                {
                    r.forceRenderingOff = true;
                    hidden_renderers.Add(r);
                }
            }
        }
        right_hand.gameObject.SetActive(true);
        left_hand.gameObject.SetActive(true);
        cam.localPosition = Vector3.zero;
        cam.localRotation = Quaternion.identity;
        right_interactor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        right_interactor.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        last_position = flow.origin.transform.position;
        lock_cursor(true);
        make_crosshair();
        Debug.Log("Desktop mode: mouse to look, WASD to move, Space to jump, left click to use, right click to throw, N for the menu.");
    }

    // Undoes begin(), for switching to the headset.
    public void end()
    {
        foreach (Behaviour b in turned_off)
        {
            if (b != null)
            {
                b.enabled = true;
            }
        }
        foreach (GameObject g in hidden_objects)
        {
            if (g != null)
            {
                g.SetActive(true);
            }
        }
        foreach (Renderer r in hidden_renderers)
        {
            if (r != null)
            {
                r.forceRenderingOff = false;
            }
        }
        right_interactor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.InputActionReference;
        right_interactor.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.InputActionReference;
        Destroy(crosshair);
        lock_cursor(false);
        flow = null;
    }

    void switch_off(Behaviour b)
    {
        if (b != null && b.enabled)
        {
            b.enabled = false;
            turned_off.Add(b);
        }
    }

    void Update()
    {
        if (flow == null || Keyboard.current == null || Mouse.current == null)
        {
            return;
        }
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            lock_cursor(false);
        }
        if (Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame)
        {
            lock_cursor(true);
            return;
        }

        bool active = Cursor.lockState == CursorLockMode.Locked || force_active;
        // No crosshair over the black screen between scenes.
        crosshair.SetActive(!flow.busy);
        if (active && !flow.busy)
        {
            // Look: turn the whole rig left and right, tilt only the camera up and down.
            // (The automatic test aims by itself; a real mouse moving must not disturb it.)
            Vector2 delta = force_active ? Vector2.zero : mouse.delta.ReadValue() * look_speed;
            flow.origin.transform.RotateAround(cam.position, Vector3.up, delta.x);
            pitch = Mathf.Clamp(pitch - delta.y, -85.0f, 85.0f);
            cam.localRotation = Quaternion.Euler(pitch, 0.0f, 0.0f);
        }
        move_body(active && !flow.busy, kb);

        // Buttons of the right controller.
        if (!mouse.leftButton.isPressed)
        {
            wait_for_release = false;
        }
        bool use = active && mouse.leftButton.isPressed && !wait_for_release;
        right_interactor.selectInput.QueueManualState(use, use ? 1.0f : 0.0f);
        right_interactor.uiPressInput.QueueManualState(use, use ? 1.0f : 0.0f);

        if (mouse.rightButton.wasPressedThisFrame && right_interactor.hasSelection)
        {
            IXRSelectInteractable held = right_interactor.interactablesSelected[0];
            throw_body = held.transform.GetComponent<Rigidbody>();
            right_interactor.selectInput.QueueManualState(false, 0.0f);
            flow.GetComponent<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>().SelectExit((IXRSelectInteractor)right_interactor, held);
            throw_frames = 2;
            wait_for_release = true;
        }
    }

    // Source engine style movement. See the comment at the top of the file.
    void move_body(bool can_move, Keyboard kb)
    {
        float dt = Time.deltaTime;
        if (body == null || !body.enabled || dt <= 0.0f)
        {
            return;
        }
        // A scene change or a teleport moved the body: forget the old speed.
        if ((flow.origin.transform.position - last_position).magnitude > 1.0f || flow.busy)
        {
            velocity = Vector3.zero;
            vertical = 0.0f;
        }

        Vector3 forward = cam.forward;
        forward.y = 0.0f;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 wish = Vector3.zero;
        if (can_move)
        {
            if (kb.wKey.isPressed) wish += forward;
            if (kb.sKey.isPressed) wish -= forward;
            if (kb.dKey.isPressed) wish += right;
            if (kb.aKey.isPressed) wish -= right;
            flow.sprint = kb.shiftKey.isPressed;
        }
        wish = wish.sqrMagnitude > 0.0f ? wish.normalized : Vector3.zero;
        float wish_speed = flow.sprint ? GameFlow.SPRINT_SPEED : GameFlow.WALK_SPEED;
        float gravity = -Physics.gravity.y;

        bool grounded = body.isGrounded && vertical <= 0.0f;
        if (grounded && can_move && kb.spaceKey.isPressed && flow.jump_allowed)
        {
            // Jump. No friction this frame, so a jump on landing keeps the speed.
            vertical = Mathf.Sqrt(2.0f * gravity * flow.jump_height);
            grounded = false;
        }
        if (grounded)
        {
            float speed = velocity.magnitude;
            if (speed > 0.0f)
            {
                float drop = Mathf.Max(speed, STOP_SPEED) * FRICTION * dt;
                velocity *= Mathf.Max(speed - drop, 0.0f) / speed;
            }
            accelerate(wish, wish_speed, wish_speed, GROUND_ACCEL, dt);
            vertical = -2.0f;                   // keeps the body pressed onto slopes
        }
        else
        {
            accelerate(wish, Mathf.Min(wish_speed, AIR_WISH_CAP), wish_speed, AIR_ACCEL, dt);
            vertical -= gravity * dt;
        }

        Vector3 before = flow.origin.transform.position;
        float falling_speed = vertical;
        CollisionFlags flags = body.Move((velocity + Vector3.up * vertical) * dt);
        Vector3 moved = (flow.origin.transform.position - before) / dt;
        moved.y = 0.0f;
        // Ran into a wall: keep only the speed that slid along it.
        // (Only for side hits: landing on bumpy ground must not eat the speed.)
        if ((flags & CollisionFlags.Sides) != 0 && moved.magnitude < velocity.magnitude - 0.01f)
        {
            velocity = moved;
        }
        if ((flags & CollisionFlags.Above) != 0 && vertical > 0.0f)
        {
            vertical = 0.0f;
        }
        if (body.isGrounded && !was_grounded && falling_speed < -2.5f)
        {
            SoundBank.play_at(SoundBank.thud(), flow.origin.transform.position, Mathf.Clamp01(-falling_speed / 8.0f) * 0.6f);
        }
        was_grounded = body.isGrounded;
        last_position = flow.origin.transform.position;
    }

    // The Source engine's accelerate: only adds speed along the wished direction, up to
    // cap. In the air the cap is small, but the amount added each frame is not, which is
    // what makes air strafing work.
    void accelerate(Vector3 wish, float cap, float wish_speed, float accel, float dt)
    {
        if (wish == Vector3.zero)
        {
            return;
        }
        float current = Vector3.Dot(velocity, wish);
        float add = cap - current;
        if (add <= 0.0f)
        {
            return;
        }
        float amount = Mathf.Min(accel * wish_speed * dt, add);
        velocity += wish * amount;
    }

    void FixedUpdate()
    {
        // Give the thrown object its speed after the grab has let go of it.
        if (throw_frames > 0)
        {
            throw_frames -= 1;
            if (throw_frames == 0 && throw_body != null && !throw_body.isKinematic)
            {
                throw_body.linearVelocity = cam.forward * 7.0f + Vector3.up * 1.5f + velocity * 0.5f;
                throw_body = null;
            }
        }
    }

    void LateUpdate()
    {
        if (flow == null)
        {
            return;
        }
        // Hold the hands in front of the camera. The right hand points at whatever is
        // under the crosshair, so its ray hits what you are looking at. While holding
        // something it is held further out, so looking down brings it close to the
        // ground (needed to plant a flag).
        float reach = right_interactor.hasSelection ? 0.55f : 0.3f;
        right_hand.position = cam.position + cam.forward * reach + cam.right * 0.18f - cam.up * 0.15f;
        // The aim point is always past the hand. (When it was nearer than the hand,
        // for example right at a wall, the hand turned round and the ray spun.)
        float distance = Mathf.Max(crosshair_distance(), reach + 0.4f);
        Vector3 target = cam.position + cam.forward * distance;
        right_hand.rotation = Quaternion.LookRotation(target - right_hand.position, cam.up);
        if (right_interactor.hasSelection)
        {
            // Keep a held item upright, like a hand would (a flag must be upright to plant).
            Vector3 flat = cam.forward;
            flat.y = 0.0f;
            if (flat.sqrMagnitude > 0.0001f)
            {
                right_hand.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            }
        }
        left_hand.position = cam.position + cam.forward * 0.45f - cam.right * 0.12f - cam.up * 0.2f;
        left_hand.rotation = cam.rotation;
        foreach (UnityEngine.XR.Interaction.Toolkit.Inputs.XRTransformStabilizer st in stabilizers)
        {
            if (st != null && st.targetTransform != null)
            {
                st.transform.SetPositionAndRotation(st.targetTransform.position, st.targetTransform.rotation);
            }
        }
    }

    // How far away the thing under the crosshair is: the nearest collider or world
    // space menu along the view direction, or 5 m when there is nothing. The player's
    // own body and the item in the hand do not count.
    float crosshair_distance()
    {
        float best = 5.0f;
        Rigidbody held = right_interactor.hasSelection ? right_interactor.interactablesSelected[0].transform.GetComponent<Rigidbody>() : null;
        int count = Physics.RaycastNonAlloc(cam.position, cam.forward, aim_hits, 50.0f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = aim_hits[i].collider;
            if (c.transform.IsChildOf(flow.origin.transform) || (held != null && c.attachedRigidbody == held))
            {
                continue;
            }
            best = Mathf.Min(best, aim_hits[i].distance);
        }
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (c.renderMode != RenderMode.WorldSpace || !c.isActiveAndEnabled)
            {
                continue;
            }
            RectTransform rt = (RectTransform)c.transform;
            Plane plane = new Plane(rt.forward, rt.position);
            float enter;
            Ray ray = new Ray(cam.position, cam.forward);
            if (!plane.Raycast(ray, out enter) || enter < 0.05f || enter > best)
            {
                continue;
            }
            Vector3 local = rt.InverseTransformPoint(ray.GetPoint(enter));
            if (rt.rect.Contains(new Vector2(local.x, local.y)))
            {
                best = enter;
            }
        }
        return best;
    }

    // Turns the view to look at a point (used by AutoTest).
    public void look_at(Vector3 point)
    {
        Vector3 dir = point - cam.position;
        Vector3 flat = new Vector3(dir.x, 0.0f, dir.z);
        float yaw = Vector3.SignedAngle(new Vector3(cam.forward.x, 0, cam.forward.z), flat, Vector3.up);
        flow.origin.transform.RotateAround(cam.position, Vector3.up, yaw);
        pitch = -Mathf.Atan2(dir.y, flat.magnitude) * Mathf.Rad2Deg;
        cam.localRotation = Quaternion.Euler(pitch, 0.0f, 0.0f);
    }

    // Speed across the ground (used by AutoTest).
    public float ground_speed()
    {
        return velocity.magnitude;
    }

    void lock_cursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    void make_crosshair()
    {
        GameObject go = new GameObject("Crosshair");
        crosshair = go;
        go.transform.SetParent(transform, false);
        Canvas c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        // A thin, see-through plus: two 1.5 px bars with a small gap in the middle.
        for (int i = 0; i < 4; i++)
        {
            GameObject bar = new GameObject("Bar" + i, typeof(RectTransform));
            bar.transform.SetParent(go.transform, false);
            UnityEngine.UI.Image img = bar.AddComponent<UnityEngine.UI.Image>();
            img.color = new Color(1, 1, 1, 0.45f);
            img.raycastTarget = false;
            RectTransform rt = bar.GetComponent<RectTransform>();
            bool vertical_bar = i < 2;
            float side = (i % 2 == 0) ? 1.0f : -1.0f;
            rt.sizeDelta = vertical_bar ? new Vector2(1.5f, 7.0f) : new Vector2(7.0f, 1.5f);
            rt.anchoredPosition = vertical_bar ? new Vector2(0, side * 6.5f) : new Vector2(side * 6.5f, 0);
        }
        UnityEngine.UI.Text help = new GameObject("Help", typeof(RectTransform)).AddComponent<UnityEngine.UI.Text>();
        help.transform.SetParent(go.transform, false);
        help.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        help.fontSize = 16;
        help.color = new Color(1, 1, 1, 0.55f);
        help.raycastTarget = false;
        help.text = "Mouse look   WASD move   Space jump (hold to hop)   Shift run   Left click use/grab (hold)   Right click throw   N menu   Esc free mouse";
        RectTransform hr = help.GetComponent<RectTransform>();
        hr.anchorMin = new Vector2(0, 0);
        hr.anchorMax = new Vector2(1, 0);
        hr.pivot = new Vector2(0.5f, 0);
        hr.anchoredPosition = new Vector2(0, 70);
        hr.sizeDelta = new Vector2(0, 24);
        help.alignment = TextAnchor.MiddleCenter;
    }
}
