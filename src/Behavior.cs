using System;

namespace WatermelonCat
{
    internal sealed class Behavior
    {
        private const double TypingHold = 1.65;
        private const double StrikeWindow = .19;
        private readonly Artwork artwork;
        private readonly double idleScale;
        private readonly Random random = new Random();
        private string anchor = "walk1", playing;
        private string gesture;
        private Clip clip;
        private double elapsed, blinkAt = 4, lastBored = -100, lastKey = -100, lastTap = -100;
        private double rate, anger, rewindDirection = 1, stillSince, lastGesture = -100;
        private double leftImpact = -100, rightImpact = -100;
        private double speed = 1;
        private double walkPhase, idleGestureAt=5, idleGestureStarted=-10;
        private int idleGesture=-1;
        private bool wakeGrumpy;
        private int hits, tapCount, hand;
        private bool leftNext;
        private bool tap, stomp, pet, happy, activeHappy, stretching, exitRequested;

        public bool Entering { get; private set; }
        public bool Leaving { get; private set; }
        public bool ExitRequested { get { return exitRequested; } }
        public bool Mirror { get; private set; }
        public double Jump { get; private set; }
        public double Twist { get; private set; }
        public double Stretch { get; private set; }
        public double LeftStrike { get; private set; }
        public double RightStrike { get; private set; }
        public string Anchor { get { return anchor; } }
        public string Action { get { return playing ?? anchor; } }
        public double Anger { get { return anger; } }
        public double Drool { get; private set; }
        public double Fury { get; private set; }
        public double Drowsiness { get; private set; }
        public double Board { get; private set; }
        public double BoardShake { get; private set; }
        public double Rub { get; private set; }
        public double WeightShift { get; private set; }
        public double Shoulder { get; private set; }
        public double WalkPhase { get { return walkPhase; } }
        public bool Walking { get { return playing == "walk"; } }
        public double WakeIrritation { get; private set; }
        public bool Asleep { get { return anchor == "sleep5" || anchor == "sleep8" || playing == "lie"; } }

        public Behavior(Artwork artwork,double idleScale=1)
        {
            this.artwork = artwork;
            this.idleScale = idleScale;
            Entering = true;
            Start("walk");
        }

        public ArtFrame Frame { get { return clip == null ? artwork.Frame(anchor) : clip.Sample(artwork, elapsed); } }

        public void Arrived()
        {
            if (!Entering) return;
            Entering = false;
            if (playing == "walk") Start("turn");
        }

        public void AdvanceWalk(double strides)
        {
            if (!Walking) return;
            walkPhase = (walkPhase+Math.Max(0,strides))%1;
            elapsed = walkPhase*clip.Duration;
        }

        public void Key(double now)
        {
            if (exitRequested) return;
            lastKey = now;
            stillSince = now;
            rate = Math.Min(16, rate + 1.35);
            hits = Math.Min(2, hits+1);
            leftNext = !leftNext;
            bool atKeyboard = anchor.StartsWith("type", StringComparison.Ordinal) || playing == "typeIn";
            double contact = now+(atKeyboard ? 0 : .012);
            if (leftNext) leftImpact = contact;
            else rightImpact = contact;
            if (anchor == "idle" && (clip == null || playing == "blink" || playing == "bored"))
                Start("typeIn");
        }

        public void DisableKeys()
        {
            lastKey = -100;
            hits = 0;
            leftImpact = rightImpact = -100;
            rate = 0;
            anger = 0;
        }

        public void Tap(double now)
        {
            if (exitRequested) return;
            stillSince = now;
            tapCount = now-lastTap <= 2.4 ? tapCount+1 : 1;
            lastTap = now;
            if (Asleep)
            {
                wakeGrumpy = true;
                tap = true;
                return;
            }
            tap = true;
            stomp |= tapCount >= 2;
            if (anchor=="idle" && (clip==null || playing=="blink" || playing=="bored"))
            {
                Start(stomp ? "stomp" : "tap");
                tap=stomp=false;
            }
        }

        public void Pet(double now)
        {
            if (exitRequested || Asleep) return;
            stillSince = now;
            if (now-lastGesture < .45) return;
            happy |= now-lastGesture < 3.4;
            lastGesture = now;
            pet = true;
        }

        public void RequestStretch() { if (!exitRequested) stretching = true; }
        public void RequestExit() { exitRequested = true; }
        public void Express(string action, double now)
        {
            if (exitRequested) return;
            if (action == "dance" && (playing == action || gesture == action)) return;
            stillSince = now;
            if (anchor == "idle" && (clip == null || playing == "blink" || playing == "bored"))
            {
                activeHappy = false;
                Start(action);
            }
            else gesture = action;
        }

        public void Update(double now, double dt, double idleSeconds, bool dragging)
        {
            stillSince = Math.Max(stillSince, now-idleSeconds);
            double idle = now-stillSince;
            double tired = Math.Max(0, Math.Min(1, (idle/idleScale-22)/46));
            Drowsiness += (tired-Drowsiness)*(1-Math.Exp(-dt/(tired > Drowsiness ? 1.4 : .38)));
            if (now-lastKey > StrikeWindow) hits = 0;
            rate *= Math.Exp(-dt/.88);
            double temper = Math.Max(0, Math.Min(1, (rate-3)/6.7));
            anger += (temper-anger)*(1-Math.Exp(-dt/(temper>anger ? .32 : .70)));

            if (clip != null && !Walking)
            {
                if (playing == "deep" && idle < 2)
                {
                    anchor = "sleep8";
                    Start("deepWake");
                }
                if (idle < 2 && rewindDirection > 0 && (playing == "drowse" ||
                    playing == "lie" && elapsed < clip.Duration*.51))
                    rewindDirection = -1;
                elapsed += dt*rewindDirection*speed;
                if (elapsed >= clip.Duration || elapsed <= 0 && rewindDirection < 0)
                {
                    string finished = playing;
                    anchor = clip.Poses[rewindDirection > 0 ? clip.Poses.Length-1 : 0];
                    clip = null;
                    playing = null;
                    if (finished == "exitTurn") Leaving = true;
                    if (finished == "typeIn" && now-lastKey < .52 && now-lastKey > .13)
                    {
                        if (leftNext) leftImpact=now;
                        else rightImpact=now;
                    }
                    if (finished == "tap" || finished == "stomp") wakeGrumpy=false;
                }
            }

            if (clip == null) Choose(now, idle, dragging);
            double progress = clip == null ? 0 : Math.Max(0, Math.Min(1, elapsed/clip.Duration));
            Twist = playing == "pet" ? Math.Sin(progress*Math.PI*2)*.76
                  : playing == "bored" ? Math.Sin(progress*Math.PI)*.55 : 0;
            Jump = playing == "surprise" ? Math.Pow(Math.Sin(progress*Math.PI), 2)*12 :
                   playing == "pet" && activeHappy ? Math.Pow(Math.Sin(progress*Math.PI), 2)*18 : 0;
            Stretch = playing == "stretch" ? Math.Pow(Math.Sin(progress*Math.PI), 2) : 0;
            bool visibleKeyboard = anchor.StartsWith("type", StringComparison.Ordinal) || playing == "typeIn";
            Board = playing == "typeIn" ? Ease((elapsed-.22)/.25) :
                    playing == "typeOut" ? 1-Ease(elapsed/.24) : visibleKeyboard ? 1 : 0;
            double force=(1+.55*anger)*Ease((Board-.54)/.4);
            LeftStrike = force*Impact(now-leftImpact, anger);
            RightStrike = force*Impact(now-rightImpact, anger);
            double strikes=Math.Min(1.7,LeftStrike+RightStrike);
            double slam=Ease((anger-.62)/.38);
            BoardShake=(Board>.95 ? slam*strikes : 0)*Math.Sin(now*73);
            Shoulder=(LeftStrike-RightStrike)*.48+Math.Sin(now*(2.1+anger*3.2))*slam*.32;
            WakeIrritation = wakeGrumpy && (playing == "deepWake" || playing == "sleepWake") ? Ease(progress*1.65)*.67 : 0;
            Rub = playing == "drowse" ? Envelope(elapsed-.54,.73) :
                  playing == "eyeRub" ? Envelope(elapsed,.75) : 0;
            WeightShift = Walking ? Math.Sin(Math.PI*2*walkPhase) : 0;

            if (playing == null && anchor == "idle" && !dragging && now >= idleGestureAt)
            {
                idleGesture=random.Next(4);
                idleGestureStarted=now;
                idleGestureAt=now+3.8+random.NextDouble()*7.5;
                if (idleGesture==2) Start("eyeRub");
            }
            double rest=playing == null && anchor == "idle" && !dragging ? Envelope(now-idleGestureStarted,1.36) : 0;
            if (idleGesture == 0) Twist+=rest*.56;
            if (idleGesture == 1) WeightShift+=rest*(Math.Sin((now-idleGestureStarted)*5)*.46);
            if (idleGesture == 3) Stretch+=rest*.55;
            double droolTarget = playing == "deep" ? progress : anchor == "sleep8" && playing == null ? 1 : 0;
            Drool += (droolTarget-Drool)*(1-Math.Exp(-dt*6));
            double furyTarget = playing == "stomp" ? Math.Sin(progress*Math.PI) :
                                playing == "tap" ? .5*Math.Sin(progress*Math.PI) : anger;
            Fury += (furyTarget-Fury)*(1-Math.Exp(-dt*9));
        }

        private static double Ease(double t)
        {
            double s=Math.Max(0,Math.Min(1,t));
            return s*s*(3-2*s);
        }

        private static double Envelope(double age,double span)
        {
            return age < 0 || age >= span ? 0 : Math.Sin(Math.PI*age/span);
        }

        private static double Impact(double age, double temper)
        {
            age*=1+temper*.32;
            if (age < 0 || age > .158) return 0;
            if (age < .023) return Math.Sin(age/.023*Math.PI*.5);
            return Math.Pow(1-(age-.023)/.135, 1.8);
        }

        private void Choose(double now, double idle, bool dragging)
        {
            if (anchor == "walk1")
            {
                Start(Entering || Leaving ? "walk" : "turn");
                return;
            }
            if (anchor == "sleep8" || anchor == "sleep5")
            {
                if (idle < 2 || exitRequested || stretching)
                    Start(anchor == "sleep8" ? "deepWake" : "sleepWake");
                else if (idle >= 120*idleScale && anchor == "sleep5") Start("deep");
                return;
            }
            if (anchor == "sleep2")
            {
                if (idle < 2 || exitRequested || stretching) Start("shallowWake");
                else if (idle >= 60*idleScale) Start("lie");
                return;
            }
            if (anchor.StartsWith("type", StringComparison.Ordinal))
            {
                bool active = now-lastKey < TypingHold && !tap && gesture == null && !exitRequested && !dragging;
                if (anchor == "type6")
                {
                    if (!active || anger < .59) Start("rageOut");
                    else if (hits > 0) Hit("rage");
                }
                else if (anchor == "type5")
                {
                    if (!active || anger < .25) Start("warmOut");
                    else if (anger >= .75) Start("rageIn");
                    else if (hits > 0) Hit("warm");
                }
                else if (!active) Start("typeOut");
                else if (anger >= .38) Start("warmIn");
                else if (hits > 0) Hit("type");
                return;
            }
            if (exitRequested)
            {
                Mirror = true;
                Start("exitTurn");
            }
            else if (dragging) return;
            else if (tap)
            {
                Start(stomp ? "stomp" : "tap");
                tap = stomp = false;
            }
            else if (gesture != null)
            {
                activeHappy = false;
                Start(gesture);
                gesture = null;
            }
            else if (hits > 0) Start("typeIn");
            else if (stretching)
            {
                stretching = false;
                Start("stretch");
            }
            else if (pet)
            {
                pet = false;
                activeHappy = happy;
                happy = false;
                Start("pet");
            }
            else if (idle >= 30*idleScale) Start("drowse");
            else if (idle >= 15*idleScale && now-lastBored >= 7)
            {
                lastBored = now;
                Start("bored");
            }
            else if (now >= blinkAt && Rub<.035)
            {
                blinkAt = now+3.1+random.NextDouble()*2.8;
                Start("blink");
            }
        }

        private void Hit(string level)
        {
            hits--;
            hand = hand < 0 ? 1 : -1;
            Start(level + (hand < 0 ? "A" : "B"));
        }

        private void Start(string name)
        {
            playing = name;
            clip = artwork.Clips[name];
            elapsed = 0;
            rewindDirection = 1;
            speed = name == "tap" || name == "stomp" ? .93+random.NextDouble()*.14 : 1;
        }
    }
}
