
using System;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace S3cR3T_G4rD3N
{

    // Five rules. Every plant follows one of them; plants of the same drawing share a rule.
    // Future = the seedlings: they never grow from good behaviour, only from the words, crouching or leaving,
    // and any bad behaviour makes them shrink (the piece "Your Ancestor" speaks to future generations).
    public enum Rule { Space, Patience, Grasp, Future }


    //  One plant of the garden.
    // All plants share this logic. Only their rule (what counts as good or bad behaviour) is different;
    // the rules are checked in GardenTimer_Tick in MainWindow.xaml.cs.
    //
    // The plant moves in whole stages: 1 (bud) to 5 (full bloom).
    // - bad behaviour: the plant shrinks one stage AT ONCE, so the visitor sees the reaction to what they
    //   just did, and then one more stage every 2 s while the behaviour goes on
    // - good behaviour: one stage bigger every 2.5 s, no step at once (damage is fast, recovery is slower)
    // - behaviour alone brings a plant up to stage 4 at most; only calm words reach stage 5
    // - a rule has to be true for REACT_FRAMES frames in a row before it counts,
    //   so a single jumpy sensor value does not make the plant shrink
    // - every plant has its own speed, so after the first step plants of the same kind
    //   do not all change at the same moment (the garden moves in a ripple)
    public class Flower
    {
        private const int NUM_STAGES = 5;
        private const int MAX_BY_BEHAVIOUR = 3;    // good behaviour opens a plant up to stage 4
        private const int REACT_FRAMES = 5;        // about 0.17 s at 30 frames per second: feels immediate
        private const int SHRINK_FRAMES = 27;      // while bad: one stage smaller every 0.9 s (after the first step at once)
        private const int GROW_FRAMES = 36;        // while good: one stage bigger every 1.2 s 
        private const int REGROW_FRAMES = 20;      // while nobody is there: one stage bigger every 0.7 s
        private const int WATER_FRAMES = 12;       // under the stream of the watering can: one stage bigger every 0.4 s


        public Rule Rule { get; private set; }
        public int Stage { get; private set; }     // 1 (bud) to 5 (full bloom)

        private Image image;                       // the Image on the garden canvas that shows this plant
        private BitmapImage[] stageImages;         // the 5 drawings of this plant (shared with plants of the same kind)

        // this plant's own timing: the normal timing divided by its speed (0.8 - 1.2)
        private int shrinkEvery;
        private int growEvery;
        private int regrowEvery;

        private int goodFrames = 0;                // how many frames in a row the behaviour was good
        private int badFrames = 0;                 // how many frames in a row the behaviour was bad
        private int regrowFrames = 0;              // how many frames nobody has been there
        private int waterFrames = 0;               // how many frames the plant has been watered


        public Flower(Rule rule, BitmapImage[] stageImages, Image image, double speed)
        {
            Rule = rule;
            this.stageImages = stageImages;
            this.image = image;
            shrinkEvery = (int)(SHRINK_FRAMES / speed);
            growEvery = (int)(GROW_FRAMES / speed);
            regrowEvery = (int)(REGROW_FRAMES / speed);

            Stage = NUM_STAGES;                    // starts in full bloom: the garden before humans arrive
            image.Source = stageImages[Stage - 1];
        }

        // called about 30 times per second while a visitor is there
        // good / bad = the result of this plant's rule in this frame (both false = neutral, nothing changes)
        public void Update(bool good, bool bad)
        {
            goodFrames = good ? goodFrames + 1 : 0;
            badFrames = bad ? badFrames + 1 : 0;
            regrowFrames = 0;

            // bad: first step when the rule has held for REACT_FRAMES, then every shrinkEvery frames
            // (% = remainder of the division: it is 0 exactly every shrinkEvery frames)
            if (badFrames >= REACT_FRAMES && (badFrames - REACT_FRAMES) % shrinkEvery == 0)
                SetStage(Stage - 1);

            // good: one step every growEvery frames, but only up to stage 4,
            // so good behaviour does not pull down a plant that the words have brought to stage 5
            else if (goodFrames > 0 && goodFrames % growEvery == 0 && Stage < MAX_BY_BEHAVIOUR)
                SetStage(Stage + 1);
        }

        // called about 30 times per second while nobody is there: the garden heals completely
        public void Regrow()
        {
            goodFrames = 0;
            badFrames = 0;
            regrowFrames++;
            if (regrowFrames % regrowEvery == 0)
                SetStage(Stage + 1);
        }

        // [ME] called about 30 times per second while the plant is under the stream of the watering can:
        // it grows stage by stage, up to full bloom
        public void Water()
        {
            waterFrames++;
            if (waterFrames % WATER_FRAMES == 0)
                SetStage(Stage + 1);
        }


        // [ME] the Image of this plant on the garden canvas (needed to let a plucked plant fly away)
        public Image PlantImage { get { return image; } }

        // [ME] the plant was pulled out by a grab: it starts again as a bud
        public void Pluck()
        {
            goodFrames = 0;
            badFrames = 0;
            SetStage(1);
        }

        // called once when a word from "Your Ancestor" was spoken calmly: one stage bigger, up to full bloom
        public void WordHeard()
        {
            SetStage(Stage + 1);
        }

        // keeps the stage between 1 and 5 and only swaps the image when the stage really changes
        private void SetStage(int newStage)
        {
            newStage = Math.Max(1, Math.Min(newStage, NUM_STAGES));
            if (newStage == Stage) return;
            Stage = newStage;
            image.Source = stageImages[Stage - 1];
        }
    }
}
