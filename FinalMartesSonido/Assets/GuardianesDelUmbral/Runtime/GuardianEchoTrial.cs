using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace GuardianesDelUmbral
{
    /// <summary>Four symbols, three randomized rounds. Only a deliberate replay keeps the same pattern.</summary>
    public sealed class GuardianEchoTrial : GuardianTrial
    {
        public enum EchoPhase { Dormant, AwaitingStart, ShowingSequence, AwaitingInput, CorrectFeedback, MistakeFeedback, Complete, Retired }
        public GuardianInteractable[] stones = Array.Empty<GuardianInteractable>();
        public GuardianInteractable replayStone;
        public Transform guideAnchor;
        public GameObject[] glyphs = Array.Empty<GameObject>();
        public Renderer[] progressRunes = Array.Empty<Renderer>();
        public TextMesh inscription;
        [Min(.3f)] public float pulseSeconds = .85f;
        [Min(.1f)] public float gapSeconds = .3f;
        [Min(.4f)] public float roundDelay = 1.2f;
        public Color sleepingColor = new Color(.12f, .21f, .19f);
        public Color echoColor = new Color(.45f, .9f, .8f);
        public Color rememberedColor = new Color(1f, .64f, .23f);
        public Color mistakeColor = new Color(.85f, .16f, .08f);
        public EchoPhase Phase { get; private set; } = EchoPhase.Dormant;
        public int CompletedRounds { get; private set; }
        public int InputIndex { get; private set; }
        public int MistakeCount { get; private set; }
        public int ShownSymbol { get; private set; } = -1;
        public int[] CurrentSequence => active && !complete ? (int[])sequences[CompletedRounds].Clone() : Array.Empty<int>();
        public override bool IsActive => active;
        public override bool IsComplete => complete;
        public override Transform GuideTarget => complete && encounter && encounter.guardian ? encounter.guardian.transform : guideAnchor;
        public override string Objective => complete ? "Liberar a Nara." : Phase == EchoPhase.AwaitingStart ? "Despertar el recuerdo en el atril." : Phase == EchoPhase.ShowingSequence || Phase == EchoPhase.MistakeFeedback ? "Recordar los símbolos." : "Repetir el recuerdo.";
        public override string ProgressLabel => complete ? "Recuerdo restaurado" : "Ecos " + CompletedRounds + " / 3" + (Phase == EchoPhase.AwaitingInput ? " · " + InputIndex + " / " + sequences[CompletedRounds].Length : "");

        static readonly int[] roundLengths = { 3, 4, 5 };
        readonly int[][] sequences = new int[roundLengths.Length][];
        static readonly string[] memoryNames = { "EL ORIGEN", "LA PÉRDIDA", "EL REGRESO" };
        static readonly string[] stoneEvents =
        {
            "Play_Sonido_Piedra",
            "Play_Sonido_Piedra_01",
            "Play_Sonido_Piedra_02",
            "Play_Sonido_Piedra_03"
        };
        const string mistakeEvent = "Play_Error_Combinacion_Minigame";
        const string completedEvent = "Play_Puzzle_completado_correctamente";
        const int stoneFadeMilliseconds = 100;

        uint stonePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        Renderer[][] symbolRenderers;
        float[] flashUntil;
        Color[] flashColors;
        MaterialPropertyBlock block;
        bool active, complete;
        float nextInput;

        void Awake() { Initialize(); RefreshVisuals(); }
        void Initialize()
        {
            if (block == null) block = new MaterialPropertyBlock();
            if (symbolRenderers != null) return;
            symbolRenderers = new Renderer[glyphs.Length][];
            flashUntil = new float[glyphs.Length]; flashColors = new Color[glyphs.Length];
            for (int i=0; i<glyphs.Length; i++) symbolRenderers[i] = glyphs[i] ? glyphs[i].GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
        }
        void Update() { if (active) RefreshVisuals(); }
        public override void BeginTrial()
        {
            Initialize();
            if (active || complete || stones.Length == 0) return;
            DrawSequence();
            active = true; Phase = EchoPhase.AwaitingStart; InputIndex = 0;
            SetInscription("LOS ECOS DE NARA"); RefreshVisuals();
        }
        public override void ResetTrial()
        {
            Initialize(); StopAllCoroutines();
            StopStoneSound();
            active = complete = false; Phase = EchoPhase.Dormant;
            CompletedRounds = InputIndex = MistakeCount = 0; ShownSymbol = -1; nextInput = 0;
            Array.Clear(flashUntil, 0, flashUntil.Length);
            SetInscription("LOS ECOS DE NARA");
            if (level) level.SetTrialProgress(stage, 0);
            RefreshVisuals();
        }
        public override void RetireTrial()
        {
            StopAllCoroutines(); active = false; ShownSymbol = -1; Phase = EchoPhase.Retired;
            StopStoneSound();
            RefreshVisuals();
        }
        public override string Prompt(GuardianInteractable item)
        {
            if (!Owns(item)) return null;
            if (complete) return "El recuerdo está completo.";
            if (!active) return "Hablar con Nara.";
            if (Phase == EchoPhase.ShowingSequence || Phase == EchoPhase.CorrectFeedback || Phase == EchoPhase.MistakeFeedback) return "El recuerdo está hablando…";
            if (item == replayStone) return Phase == EchoPhase.AwaitingStart ? (CompletedRounds == 0 ? "Despertar el recuerdo" : "Recordar el siguiente eco") : "Ver el recuerdo otra vez";
            return Phase == EchoPhase.AwaitingInput ? item.displayName : "El atril guarda el recuerdo.";
        }
        bool Owns(GuardianInteractable item) => item && (item == replayStone || Array.IndexOf(stones, item) >= 0);
        public override bool TryInteract(GuardianInteractable item)
        {
            if (!Owns(item)) return false;
            if (!active || complete || !level || level.Stage != stage) return true;
            if (Phase == EchoPhase.ShowingSequence || Phase == EchoPhase.CorrectFeedback || Phase == EchoPhase.MistakeFeedback) return true;
            if (Time.time < nextInput) return true;
            nextInput = Time.time + .12f;
            if (item == replayStone)
            {
                StopStoneSound();
                StopAllCoroutines(); InputIndex = 0; FrameSymbols(); StartCoroutine(ShowRound()); return true;
            }
            if (Phase != EchoPhase.AwaitingInput) return true;
            int index = Array.IndexOf(stones, item);
            if (index != sequences[CompletedRounds][InputIndex])
            {
                StopStoneSound();
                PlayFeedback(mistakeEvent);
                MistakeCount++; InputIndex=0; Phase=EchoPhase.MistakeFeedback;
                // The completed rounds stay intact; only this round's input is cleared.
                for (int i=0;i<glyphs.Length;i++) Flash(i,mistakeColor,.7f);
                level.ShowNotice("El recuerdo se desordenó.",2f);
                StartCoroutine(PrepareNextAttempt()); return true;
            }
            PlayStone(index);
            Flash(index, rememberedColor, .42f); InputIndex++;
            if (InputIndex == sequences[CompletedRounds].Length)
            {
                CompletedRounds++; InputIndex=0;
                level.SetTrialProgress(stage,CompletedRounds);
                if (CompletedRounds == 1 || CompletedRounds == sequences.Length)
                    PlayFeedback(completedEvent);
                if (CompletedRounds==sequences.Length)
                {
                    complete=true; Phase=EchoPhase.Complete; ShownSymbol=-1;
                    SetInscription("LA MEMORIA PERMANECE");
                    level.ShowNotice("Los tres ecos vuelven a Nara.",3f); RefreshVisuals();
                }
                else
                {
                    Phase=EchoPhase.CorrectFeedback;
                    level.ShowNotice(CompletedRounds==1 ? "El origen permanece." : "La pérdida encontró su lugar.",2f);
                    StartCoroutine(PrepareNextAttempt());
                }
            }
            return true;
        }
        IEnumerator PrepareNextAttempt()
        {
            DrawSequence();
            yield return new WaitForSeconds(roundDelay);
            Phase = EchoPhase.AwaitingStart;
            SetInscription(memoryNames[CompletedRounds]);
        }
        void DrawSequence()
        {
            var previous = sequences[CompletedRounds];
            var sequence = new int[roundLengths[CompletedRounds]];
            do
            {
                sequence[0] = UnityEngine.Random.Range(0, stones.Length);
                for (int i = 1; i < sequence.Length && stones.Length > 1; i++)
                {
                    // Skip the last stone so consecutive pulses are easy to distinguish.
                    int pick = UnityEngine.Random.Range(0, stones.Length - 1);
                    sequence[i] = pick >= sequence[i - 1] ? pick + 1 : pick;
                }
            } while (stones.Length > 1 && previous != null && sequence.SequenceEqual(previous));
            sequences[CompletedRounds] = sequence;
        }
        void FrameSymbols()
        {
            if (!level || !level.player) return;
            Vector3 center=Vector3.zero; int count=0;
            foreach (var glyph in glyphs) if (glyph) { center+=glyph.transform.position; count++; }
            if (count>0) level.player.LookAt(center/count);
        }
        IEnumerator ShowRound()
        {
            Phase=EchoPhase.ShowingSequence; ShownSymbol=-1; InputIndex=0;
            SetInscription(memoryNames[CompletedRounds]);
            yield return new WaitForSeconds(roundDelay);
            foreach(int symbol in sequences[CompletedRounds])
            {
                PlayStone(symbol);
                ShownSymbol=symbol; Flash(symbol,echoColor,pulseSeconds);
                yield return new WaitForSeconds(pulseSeconds); ShownSymbol=-1;
                yield return new WaitForSeconds(gapSeconds);
            }
            StopStoneSound();
            Phase=EchoPhase.AwaitingInput;
            SetInscription(memoryNames[CompletedRounds]);
        }

        void PlayStone(int index)
        {
            StopStoneSound();
            if (index >= stoneEvents.Length || index >= stones.Length || !stones[index] || !AkSoundEngine.IsInitialized())
                return;
            stonePlayingId = AkSoundEngine.PostEvent(stoneEvents[index], stones[index].gameObject);
        }

        void StopStoneSound()
        {
            if (stonePlayingId == AkSoundEngine.AK_INVALID_PLAYING_ID) return;
            if (AkSoundEngine.IsInitialized()) AkSoundEngine.StopPlayingID(stonePlayingId, stoneFadeMilliseconds);
            stonePlayingId = AkSoundEngine.AK_INVALID_PLAYING_ID;
        }

        void PlayFeedback(string eventName)
        {
            if (AkSoundEngine.IsInitialized())
                AkSoundEngine.PostEvent(eventName, replayStone ? replayStone.gameObject : gameObject);
        }

        void Flash(int index,Color color,float seconds)
        { if(index<0||index>=flashUntil.Length)return; flashColors[index]=color; flashUntil[index]=Time.time+seconds; }
        void RefreshVisuals()
        {
            Initialize();
            for(int i=0;i<symbolRenderers.Length;i++)
            {
                float amount=complete?1f:active?Mathf.Clamp01((flashUntil[i]-Time.time)*7f):0f;
                Color lit=complete?rememberedColor:flashColors[i];
                Color color=Color.Lerp(sleepingColor,lit,amount);
                foreach(var renderer in symbolRenderers[i]) ColorRenderer(renderer,color,Mathf.Lerp(.35f,1.6f,amount));
            }
            for(int i=0;i<progressRunes.Length;i++)
                ColorRenderer(progressRunes[i],i<CompletedRounds?rememberedColor:sleepingColor,i<CompletedRounds?1.4f:.08f);
        }
        void ColorRenderer(Renderer renderer,Color color,float intensity)
        {
            if(!renderer)return;
            block.Clear();block.SetColor("_UnlitColor",color);block.SetColor("_BaseColor",color);
            block.SetColor("_EmissiveColor",color*intensity);renderer.SetPropertyBlock(block);
        }
        void SetInscription(string text) { if(inscription)inscription.text=text; }
        void OnDisable()
        {
            StopAllCoroutines();
            StopStoneSound();
        }
    }
}
