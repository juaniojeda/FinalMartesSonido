using UnityEngine;

namespace GuardianesDelUmbral
{
    // Kitty_001 has a bind pose but no clips. Pose the bones from the bind rotations
    // every frame, so holding a line or pausing never accumulates transforms.
    internal sealed class LumbreSpirit
    {
        readonly struct Joint
        {
            readonly Transform bone;
            readonly Quaternion rest;

            internal Joint(Transform target)
            {
                bone = target;
                rest = bone.localRotation;
            }

            internal void Pose(Quaternion delta) => bone.rotation = delta * bone.parent.rotation * rest;
        }

        readonly struct Leg
        {
            readonly Joint upper, middle, lower, paw;
            internal Leg(System.Func<string, Transform> find, string side, bool front)
            {
                string prefix = front ? "front_" : "";
                upper = new Joint(find(prefix + "shoulder" + side));
                middle = new Joint(find(prefix + "thigh" + side));
                lower = new Joint(find(prefix + "shin" + side));
                paw = new Joint(find((front ? "front_foot" : "foot") + side));
            }

            internal void Bend(Vector3 axis, float a, float b, float c, float d)
            {
                upper.Pose(Quaternion.AngleAxis(a, axis));
                middle.Pose(Quaternion.AngleAxis(b, axis));
                lower.Pose(Quaternion.AngleAxis(c, axis));
                paw.Pose(Quaternion.AngleAxis(d, axis));
            }
        }

        readonly Transform model, hips, ribcage, wisp;
        readonly (Transform emitter, Vector3 scale)[] glow;
        readonly TrailRenderer trail;
        readonly bool trailHidden;
        readonly Vector3 hipOrigin;
        readonly SkinnedMeshRenderer fur;
        readonly Quaternion facing, eyeBasis;
        readonly Transform skull;
        readonly Joint pelvis, chest, shoulders, neck, head, jaw, leftEar, rightEar;
        readonly Leg[] front, back;
        readonly Joint[] tail;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        static readonly int Soul = Shader.PropertyToID("_Soul");
        static readonly int Spirit = Shader.PropertyToID("_Spirit");
        static readonly int Anchor = Shader.PropertyToID("_Anchor");
        static readonly int EyeRight = Shader.PropertyToID("_EyeRight");
        static readonly int EyeUp = Shader.PropertyToID("_EyeUp");
        const float ModelHeight = .216f;
        float clock;

        internal LumbreSpirit(GameObject source, Transform parent, Transform guide)
        {
            model = Object.Instantiate(source, parent, false).transform;
            model.name = "Lumbre · alma del bosque";
            var animator = model.GetComponent<Animator>();
            if (animator) animator.enabled = false;
            fur = model.GetComponentInChildren<SkinnedMeshRenderer>();
            fur.updateWhenOffscreen = true;
            fur.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fur.receiveShadows = false;

            var bones = model.GetComponentsInChildren<Transform>(true);
            Transform Find(string name) => System.Array.Find(bones, b => b.name == name);
            skull = Find("scull");
            hips = Find("spine.005");
            hipOrigin = hips.localPosition;
            var forward = Vector3.ProjectOnPlane(skull.position - hips.position, Vector3.up);
            facing = Quaternion.FromToRotation(forward, Vector3.back) * model.rotation;
            eyeBasis = Quaternion.Inverse(skull.rotation) * Quaternion.LookRotation(-forward, Vector3.up);
            pelvis = new Joint(hips);
            chest = new Joint(Find("spine.006"));
            ribcage = Find("spine.007");
            shoulders = new Joint(ribcage);
            neck = new Joint(Find("spine.008"));
            head = new Joint(skull);
            jaw = new Joint(Find("jaw"));
            leftEar = new Joint(Find("ear.L"));
            rightEar = new Joint(Find("ear.R"));
            front = new[] { new Leg(Find, ".L", true), new Leg(Find, ".R", true) };
            back = new[] { new Leg(Find, ".L", false), new Leg(Find, ".R", false) };
            tail = System.Array.ConvertAll(new[] { "spine.004", "spine.003", "spine.002", "spine.001", "spine" },
                name => new Joint(Find(name)));

            // The guide belongs to the forest. Borrow its live particles without reparenting it.
            wisp = guide;
            trail = guide.GetComponent<TrailRenderer>();
            trailHidden = trail && trail.forceRenderingOff;
            glow = System.Array.ConvertAll(guide.GetComponentsInChildren<ParticleSystem>(),
                ps => (ps.transform, ps.transform.localScale));
        }

        internal void Dispose()
        {
            foreach (var (emitter, scale) in glow)
                if (emitter) emitter.localScale = scale;
            if (trail) trail.forceRenderingOff = trailHidden;
            if (model) Object.Destroy(model.gameObject);
        }

        static float Pulse(float time, float center, float width)
        {
            float d = (time - center) / width;
            return Mathf.Exp(-d * d);
        }

        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, (t - a) / (b - a));

        internal void Pose(Vector3 center, float height, float reveal, int reply = -1, float elapsed = 0,
            float departure = -1, float flight = 0, float flare = 0, float mouth = -1)
        {
            Vector3 path = center;
            clock += Time.deltaTime;
            float breath = Mathf.Sin(2.65f * clock);
            float sway = Mathf.Sin(1.55f * clock);
            float inspect = reply == 0 ? Pulse(elapsed, .95f, .57f) : 0;
            float bow = reply == 1 ? Pulse(elapsed, 1.24f, .51f) : 0;
            float invite = reply == 2 ? Pulse(elapsed, 1.38f, .49f) : 0;
            float lookUp = reply == 2 ? Ease(1.21f, 2.35f, elapsed) : 0;
            if (departure >= 0) lookUp = 1 - Ease(.05f, .74f, departure);
            float blink = Mathf.Max(Pulse(clock % 4.6f, 3.34f, .115f), Mathf.SmoothStep(0, 1, (bow - .55f) / .44f));
            float talk = mouth >= 0 ? mouth : reply < 0 ? 0 : Pulse(elapsed, .16f, .11f) + .84f * Pulse(elapsed, .48f, .13f)
                + .67f * Pulse(elapsed, 1.01f + reply * .09f, .12f) + .48f * Pulse(elapsed, 1.81f, .135f);

            // Settle onto the haunches, shift weight, compress before the leap, then
            // alternate reaching and gathering the paws as the cat bounds up the spiral.
            float sit = Ease(2.67f, 3.53f, clock) * (1 - Ease(.03f, .68f, departure));
            float turn = Ease(.32f, 1.63f, departure);
            float crouch = Pulse(departure, 1.34f, .235f);
            float run = Ease(1.36f, 1.9f, departure);
            float stride = (departure - 1.7f) * 8.15f;
            float bound = Mathf.Cos(stride) * run;
            float heading = -110 - 136 * (Ease(.105f, .37f, flight) - Ease(.61f, .90f, flight));
            float yaw = Mathf.Lerp(37 + 4 * sway - 6 * inspect, heading, turn);
            Quaternion body = Quaternion.Euler(0, yaw, 0);
            Vector3 right = body * Vector3.right;
            Vector3 nose = body * Vector3.back;
            float lift = (22 - 7 * flight) * run + 8 * bound;
            float scale = height / ModelHeight;
            model.localScale = Vector3.one * scale;
            center += height * (Vector3.up * (.019f * breath + .038f * bound) + right * (.019f * sway));
            model.SetPositionAndRotation(center - Vector3.up * (.49f * height),
                Quaternion.AngleAxis(lift, right) * body * facing);
            hips.localPosition = hipOrigin;
            hips.position += scale * (Vector3.down * (.062f * sit + .034f * crouch + .006f * bow)
                + right * (.007f * sway + .008f * inspect - .008f * invite));

            float bend = 35 * sit;
            pelvis.Pose(Quaternion.AngleAxis(bend - 4 * crouch - 4 * bound, right));
            chest.Pose(Quaternion.AngleAxis(2.1f * breath + 6 * bound - 4 * bow, right));
            shoulders.Pose(Quaternion.AngleAxis(2 * sway + 4 * inspect - 4 * invite, nose));
            neck.Pose(Quaternion.AngleAxis(-23 * sit - 3 - 5 * bow + 12 * lookUp + 3 * talk + 7 * run, right));
            head.Pose(Quaternion.AngleAxis((-yaw - 3 + 11 * inspect - 17 * lookUp + 4 * sway) * (1 - turn), Vector3.up)
                * Quaternion.AngleAxis(-3 - 12 * sit - 11 * bow - 16 * inspect + 12 * lookUp + 7 * turn, right)
                * Quaternion.AngleAxis(4 * breath + 14 * inspect - 11 * invite, nose));
            Quaternion face = skull.rotation * eyeBasis;
            Vector3 faceRight = face * Vector3.right;
            Vector3 faceUp = face * Vector3.up;
            jaw.Pose(Quaternion.AngleAxis(-19 * talk, faceRight));
            leftEar.Pose(Quaternion.AngleAxis(18 * Pulse(clock % 3.3f, .42f, .123f) + 5 * talk + 9 * bow, nose));
            rightEar.Pose(Quaternion.AngleAxis(-21 * Pulse(clock % 3.3f, .63f, .16f) - 6 * talk - 8 * inspect, nose));

            for (int i = 0; i < 2; i++)
            {
                float step = Mathf.Sin(departure * 13 + i * Mathf.PI) * turn * (1 - run);
                float paw = (i == 0 ? inspect : invite * (.86f + .14f * Mathf.Cos(elapsed * 13))) + .47f * Mathf.Max(0, step);
                float reach = (.5f + .5f * Mathf.Cos(stride - .67f * i)) * run;
                float tuck = run - reach;
                front[i].Bend(right, -28 * sit + 36 * paw - 21 * crouch + 36 * reach + 6 * tuck,
                    -70 * paw + 7 * reach - 52 * tuck - 27 * crouch,
                    96 * paw + 17 * reach + 91 * tuck + 87 * crouch,
                    -7 * sit - 92 * paw - 48 * reach - 89 * tuck - 35 * crouch);
                float kick = (.5f + .5f * Mathf.Cos(stride - 1.07f - i * .57f)) * run;
                back[i].Bend(right, -15 * kick + 9 * step, 33 * sit + 26 * crouch - 36 * kick + 32 * (run - kick),
                    -74 * sit - 38 * crouch + 33 * kick - 65 * (run - kick), 6 * sit - 34 * kick + 17 * crouch);
            }
            for (int j = 0; j < tail.Length; j++)
            {
                float beat = clock * 2.21f - j * .72f;
                float curl = Mathf.Lerp(-9, j == 0 ? 7 : -16, sit);
                tail[j].Pose(Quaternion.AngleAxis(11 * Mathf.Sin(beat) + 10 * sit + 5 * bound, Vector3.up)
                    * Quaternion.AngleAxis(curl + 7 * Mathf.Cos(beat) + 11 * run, right));
            }
            // The offset is in Kitty's spine.007 bind space, just behind the sternum.
            // Merge at the reveal, then let the light return to the burst as the fur dissolves.
            float merge = Ease(.06f, .62f, reveal);
            Vector3 heart = ribcage.TransformPoint(new Vector3(0, .025f, -.034f));
            wisp.position = Vector3.Lerp(path, heart, merge);
            float phase = clock % 1.18f;
            float pulse = 1 + .16f * Pulse(phase, .24f, .10f) + .08f * Pulse(phase, .46f, .09f);
            float glowScale = Mathf.Lerp(1, height * .54f * pulse, merge);
            foreach (var (emitter, restScale) in glow) emitter.localScale = restScale * glowScale;
            if (trail) trail.forceRenderingOff = trailHidden || merge > .35f || departure >= 0;
            properties.SetVector(Soul, new Vector4(heart.x, heart.y, heart.z, merge * pulse));

            float glance = .17f * inspect - .055f * sway;
            float gazeHeight = -.22f * inspect + .15f * lookUp - .055f;
            properties.SetVector(EyeRight, new Vector4(faceRight.x, faceRight.y, faceRight.z, glance));
            properties.SetVector(EyeUp, new Vector4(faceUp.x, faceUp.y, faceUp.z, gazeHeight));
            properties.SetVector(Anchor, new Vector4(center.x, center.y, center.z, 1 / height));
            properties.SetVector(Spirit, new Vector4(clock, reveal, flare, blink));
            fur.SetPropertyBlock(properties);
        }
    }
}
