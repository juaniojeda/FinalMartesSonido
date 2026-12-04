using System;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>Carry one flame between shelters; failure returns the light, never the player.</summary>
    public sealed class GuardianFlameTrial : GuardianTrial
    {
        public enum WindPhase { Calm, Warning, Gust }
        public GuardianInteractable[] braziers = Array.Empty<GuardianInteractable>();
        public GameObject[] brazierFlames = Array.Empty<GameObject>();
        public Transform[] shelterAnchors = Array.Empty<Transform>();
        public Vector3[] shelterSizes = Array.Empty<Vector3>();
        public Transform finalShelterAnchor;
        public Vector3 finalShelterSize = new Vector3(7, 4, 9);
        public GameObject finalShelterVisual;
        public Transform carriedFlame;
        public Renderer[] carriedRenderers = Array.Empty<Renderer>();
        public ParticleSystem[] carriedParticles = Array.Empty<ParticleSystem>();
        public ParticleSystem windParticles;
        public Renderer[] windRunes = Array.Empty<Renderer>();
        [Min(.5f)] public float calmSeconds=4.5f, warningSeconds=1.8f, gustSeconds=4.5f;
        [Min(.01f)] public float exposedDrain=.38f, shelteredRecovery=.55f;
        [Min(.1f)] public float checkpointSeconds=1.25f;
        [Min(.5f)] public float checkpointDistance=1.55f;
        public override bool IsActive => active;
        public override bool IsComplete => complete;
        public bool IsCarrying { get; private set; }
        public float Charge { get; private set; }
        public int CheckpointIndex { get; private set; }
        public WindPhase Phase { get; private set; }
        public bool IsSheltered { get; private set; }
        public bool FinalShelterActive => active && CheckpointIndex >= 2;
        public float WindStrength { get; private set; }
        public float CheckpointProgress => Mathf.Clamp01(checkpointTime / Mathf.Max(.1f,checkpointSeconds));
        public int ExtinctionCount { get; private set; }
        public GuardianInteractable ActiveSource => braziers.Length>CheckpointIndex ? braziers[CheckpointIndex] : null;
        public GuardianInteractable CurrentTarget => braziers.Length>CheckpointIndex+1 ? braziers[CheckpointIndex+1] : null;
        public override Transform GuideTarget => !active || complete ? (encounter && encounter.guardian ? encounter.guardian.transform : null)
            : !IsCarrying ? (ActiveSource ? ActiveSource.transform : null) : (CurrentTarget ? CurrentTarget.transform : null);
        public override string Objective => complete ? "Liberar a Elian." : !IsCarrying ? "Recuperar la llama del brasero."
            : CheckpointIndex>=2 ? "Llevar la llama al altar." : "Llegar al próximo refugio.";
        public override string ProgressLabel => complete ? "El altar vuelve a arder" : !active ? "La última llama"
            : "Refugios " + CheckpointIndex + "/2" + (IsCarrying ? IsSheltered ? " · A cubierto" : " · A la intemperie" : " · Llama en el brasero");

        bool active, complete;
        float clock, checkpointTime;
        MaterialPropertyBlock block;
        Color[] carriedColors, carriedEmissions;
        float[] particleRates;
        Vector3 carriedScale=Vector3.one;
        bool initialized;

        void Awake() { Initialize(); ResetTrial(); }
        void Initialize()
        {
            if(initialized)return;
            block=new MaterialPropertyBlock();
            carriedColors=new Color[carriedRenderers.Length];carriedEmissions=new Color[carriedRenderers.Length];
            for(int i=0;i<carriedRenderers.Length;i++)
            {
                var m=carriedRenderers[i] ? carriedRenderers[i].sharedMaterial : null;
                carriedColors[i]=m&&m.HasProperty("_UnlitColor")?m.GetColor("_UnlitColor"):Color.white;
                carriedEmissions[i]=m&&m.HasProperty("_EmissiveColor")?m.GetColor("_EmissiveColor"):Color.black;
            }
            particleRates=new float[carriedParticles.Length];
            for(int i=0;i<carriedParticles.Length;i++)if(carriedParticles[i])particleRates[i]=carriedParticles[i].emission.rateOverTimeMultiplier;
            if(carriedFlame)carriedScale=carriedFlame.localScale;
            initialized=true;
        }
        public override void BeginTrial()
        {
            Initialize(); if(active||complete)return;
            active=true;clock=0;Charge=1;Phase=WindPhase.Calm;CheckpointIndex=0;checkpointTime=0;
            level.SetTrialProgress(stage,0);
            level.ShowNotice("La llama necesita refugio cuando arrecia el viento.",4f);
            RefreshVisuals();
        }
        public override void ResetTrial()
        {
            Initialize();active=complete=IsCarrying=IsSheltered=false;Charge=1;CheckpointIndex=0;checkpointTime=clock=0;
            Phase=WindPhase.Calm;WindStrength=0;ExtinctionCount=0;
            if(encounter&&encounter.actor)encounter.actor.SetProtectingFlame(false);
            if(level)level.SetTrialProgress(stage,0);
            RefreshVisuals();
        }
        public override void RetireTrial()
        {
            active=false;IsCarrying=false;
            // The actor leaves its protective pose as part of the following release animation.
            if(windParticles)windParticles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            RefreshVisuals();
        }
        void Update()
        {
            if(!active||complete||!level||!level.player||level.Stage!=stage||level.IsIntroducingGuardian||level.IsReleasingGuardian)return;
            if(level.player.CanControl)Step(Time.deltaTime,level.player.transform.position);
        }
        void LateUpdate()
        {
            if(!carriedFlame||!IsCarrying||!level||!level.player||!level.player.viewCamera)return;
            var eye=level.player.viewCamera.transform;
            carriedFlame.SetPositionAndRotation(eye.TransformPoint(new Vector3(.32f,-.25f,.95f)),eye.rotation*Quaternion.Euler(0,Time.time*25,0));
            carriedFlame.localScale=carriedScale*(.72f+Charge*.28f)*(1+Mathf.Sin(Time.time*3)*.035f);
        }
        // Deterministic gameplay step used by Update and by the disposable Play-mode regression fixture.
        public void Step(float deltaTime,Vector3 playerPosition)
        {
            if(!active||complete||deltaTime<=0)return;
            float remaining=deltaTime;
            while(remaining>0)
            {
                float dt=Mathf.Min(.05f,remaining);remaining-=dt;
                float cycle=Mathf.Max(.5f,calmSeconds)+Mathf.Max(.5f,warningSeconds)+Mathf.Max(.5f,gustSeconds);
                clock=Mathf.Repeat(clock+dt,cycle);
                Phase=clock<calmSeconds?WindPhase.Calm:clock<calmSeconds+warningSeconds?WindPhase.Warning:WindPhase.Gust;
                WindStrength=Phase==WindPhase.Gust?1:Phase==WindPhase.Warning?Mathf.InverseLerp(calmSeconds,calmSeconds+warningSeconds,clock)*.65f:.08f;
                IsSheltered=ShelteredAt(playerPosition);
                if(IsCarrying)
                {
                    if(IsSheltered)Charge=Mathf.Min(1,Charge+shelteredRecovery*dt);
                    else if(Phase==WindPhase.Gust)Charge=Mathf.Max(0,Charge-exposedDrain*dt);
                    if(Charge<=0){Extinguish();continue;}
                    if(CheckpointIndex<2 && CurrentTarget && IsSheltered && HorizontalDistance(playerPosition,CurrentTarget.transform.position)<checkpointDistance)
                    {
                        checkpointTime+=dt;
                        if(checkpointTime>=checkpointSeconds)LightCheckpoint();
                    }
                    else checkpointTime=0;
                }
            }
            RefreshVisuals();
        }
        public bool ShelteredAt(Vector3 position)
        {
            for(int i=0;i<shelterAnchors.Length&&i<shelterSizes.Length;i++)
                if(Contains(shelterAnchors[i],shelterSizes[i],position))return true;
            return FinalShelterActive && Contains(finalShelterAnchor,finalShelterSize,position);
        }
        static bool Contains(Transform anchor,Vector3 size,Vector3 position)
        {
            if(!anchor)return false;
            var p=anchor.InverseTransformPoint(position+Vector3.up*.9f);
            return Mathf.Abs(p.x)<=size.x*.5f && p.y>=-.1f && p.y<=size.y && Mathf.Abs(p.z)<=size.z*.5f;
        }
        static float HorizontalDistance(Vector3 a,Vector3 b)=>new Vector2(a.x-b.x,a.z-b.z).magnitude;
        void Extinguish()
        {
            IsCarrying=false;Charge=0;checkpointTime=0;ExtinctionCount++;
            level.ShowNotice("La llama regresó al último brasero.",3.5f);
            // No respawn, no player transform changes, no checkpoint loss.
        }
        void LightCheckpoint()
        {
            CheckpointIndex++;checkpointTime=0;Charge=1;
            level.SetTrialProgress(stage,CheckpointIndex);
            if(CheckpointIndex>=2)
            {
                if(encounter&&encounter.actor)encounter.actor.SetProtectingFlame(true);
                level.ShowNotice("Elian sostiene un refugio hasta el altar.",3.5f);
            }
            else level.ShowNotice("El brasero conserva tu llama.",2.5f);
        }
        public override bool TryInteract(GuardianInteractable item)
        {
            if(!item||item.kind!=InteractionKind.Trial||item.stage!=stage||Array.IndexOf(braziers,item)<0)return false;
            if(!active||complete)return true;
            int index=Array.IndexOf(braziers,item);
            if(!IsCarrying && index==CheckpointIndex)
            {
                IsCarrying=true;Charge=1;checkpointTime=0;
                // The first pickup offers a short calm window, then a readable warning before danger.
                if(CheckpointIndex==0&&ExtinctionCount==0)clock=Mathf.Max(0,calmSeconds-2f);
                if(carriedFlame)carriedFlame.gameObject.SetActive(true);
                foreach(var ps in carriedParticles)if(ps){ps.Clear(true);ps.Play(true);}
                RefreshVisuals();return true;
            }
            if(IsCarrying&&index==3&&CheckpointIndex==2)
            {
                complete=true;IsCarrying=false;Charge=1;checkpointTime=0;
                level.SetTrialProgress(stage,3);level.ShowNotice("El altar vuelve a arder. Elian recuperó su fuerza.",4f);
                RefreshVisuals();return true;
            }
            return true;
        }
        public override bool ShowsInteractionKey(GuardianInteractable item)
        {
            if(!active || complete || !item) return false;
            int index=Array.IndexOf(braziers,item);
            return !IsCarrying ? index==CheckpointIndex : index==3 && CheckpointIndex==2;
        }
        public override string Prompt(GuardianInteractable item)
        {
            if(!item)return "";
            int index=Array.IndexOf(braziers,item);
            if(index<0)return "";
            if(complete)return "El altar está encendido";
            if(!active)return "Hablar con Elian";
            if(!IsCarrying)return index==CheckpointIndex?"Tomar la llama":"La llama está en el último brasero";
            if(index==3)return CheckpointIndex==2?"Encender el altar":"Los braseros siguen apagados";
            if(index==CheckpointIndex+1)return CheckpointProgress>0?"Resguardando la llama":"Acercarse al brasero";
            return "Llama resguardada";
        }
        void RefreshVisuals()
        {
            if(carriedFlame)carriedFlame.gameObject.SetActive(active&&IsCarrying&&!complete);
            for(int i=0;i<brazierFlames.Length;i++)if(brazierFlames[i])
                brazierFlames[i].SetActive((active||complete) && (complete ? true : i<=CheckpointIndex && (!IsCarrying || i<CheckpointIndex)));
            if(finalShelterVisual)finalShelterVisual.SetActive(FinalShelterActive);
            if(block==null)return;
            float strength=.2f+.8f*Charge;
            for(int i=0;i<carriedRenderers.Length;i++)if(carriedRenderers[i])
            {
                var color=carriedColors[i];color*=strength;color.a=carriedColors[i].a;
                block.Clear();block.SetColor("_UnlitColor",color);block.SetColor("_EmissiveColor",carriedEmissions[i]*strength);
                carriedRenderers[i].SetPropertyBlock(block);
            }
            for(int i=0;i<carriedParticles.Length;i++)if(carriedParticles[i])
            {var e=carriedParticles[i].emission;e.rateOverTimeMultiplier=particleRates[i]*(.25f+Charge*.75f);}
            if(windParticles)
            {
                var e=windParticles.emission;e.rateOverTime=active&&!complete?(Phase==WindPhase.Gust?65:Phase==WindPhase.Warning?20:2):0;
                if(active&&!complete&&!windParticles.isPlaying)windParticles.Play();
                if((!active||complete)&&windParticles.isPlaying)windParticles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            Color windColor=Phase==WindPhase.Calm?new Color(.32f,.62f,.66f):Phase==WindPhase.Warning?new Color(.9f,.47f,.12f):new Color(.78f,.33f,.12f);
            block.Clear();block.SetColor("_UnlitColor",windColor);block.SetColor("_EmissiveColor",windColor*(active?.3f+WindStrength*.35f:.1f));
            foreach(var r in windRunes)if(r)r.SetPropertyBlock(block);
        }
    }
}
