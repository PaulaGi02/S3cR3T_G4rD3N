using System;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace S3cR3T_G4rD3N
{
    // All plants follow one of them; plants of the same drawing share a rule.
    public enum Rule { Space, Silence, Distance, Patience, Grasp, Future }

    // All plants share this logic. Only their rule (what counts as good or bad behaviour) is different;
    // the rules are checked in GardenTimer_Tick in MainWindow.xaml.cs.
    //
    // Bloom goes from 0 (bud, stage 1) to 1 (full bloom, stage 5):
    // - bad behaviour closes the plant fast, good behaviour opens it slowly (damage is fast, recovery is slow)
    // - behaviour alone brings a plant up to stage 4 at most; only calm words reach stage 5
    // - a rule has to be true for HOLD_FRAMES frames in a row before it counts, so jumpy sensor values do not make the plant flicker between two stages
    // - every plant has its own speed, so plants of the same kind do not all change at the same moment
    public class Flower
    {
        private const int NUM_STAGES = 5;
        private const int HOLD_FRAMES = 15;             // about 0.5 s at 30 frames per second
        private const double CLOSE_SPEED = 0.008;       // per frame: full bloom -> bud in about 4 s
        private const double OPEN_SPEED = 0.004;        // per frame: bud -> stage 4 in about 5 s (half as fast as closing)
        private const double REGROW_SPEED = 0.01;       // per frame while nobody is there: bud -> full bloom in about 3 s
        private const double MAX_BY_BEHAVIOUR = 0.75;   // lies in stage 4 (0.6 - 0.8)
        private const double WORD_BOOST = 0.25;         // one calm word = a bit more than one stage

        public Rule Rule { get; private set; }
        public double Bloom { get; private set; } = 1.0;   // starts in full bloom: the garden before humans arrive
        public int Stage { get; private set; }             // 1 (bud) to 5 (full bloom)

        private Image image;                               // the Image on the garden canvas that shows this plant
        private BitmapImage[] stageImages;                 // the 5 drawings of this plant (shared with plants of the same kind)
        private double speed;                              // 0.8 - 1.2: this plant's own pace
        private int goodFrames = 0;                        // how many frames in a row the behaviour was good
        private int badFrames = 0;                         // how many frames in a row the behaviour was bad

        public Flower(Rule rule, BitmapImage[] stageImages, Image image, double speed)
        {
            Rule = rule;
            this.stageImages = stageImages;
            this.image = image;
            this.speed = speed;
            ShowStage();
        }

        // called about 30 times per second while a visitor is there
        // good / bad = the result of this plant's rule in this frame (both false = neutral, nothing changes)
        public void Update(bool good, bool bad)
        {
            goodFrames = good ? goodFrames + 1 : 0;
            badFrames = bad ? badFrames + 1 : 0;

            if (badFrames >= HOLD_FRAMES)
                Bloom = Math.Max(Bloom - CLOSE_SPEED * speed, 0);
            else if (goodFrames >= HOLD_FRAMES && Bloom < MAX_BY_BEHAVIOUR)
                Bloom = Math.Min(Bloom + OPEN_SPEED * speed, MAX_BY_BEHAVIOUR);
            // the "Bloom < MAX_BY_BEHAVIOUR" check: good behaviour must not pull down
            // a plant that the words have brought to stage 5

            ShowStage();
        }

        // called about 30 times per second while nobody is there: the garden heals completely
        public void Regrow()
        {
            goodFrames = 0;
            badFrames = 0;
            Bloom = Math.Min(Bloom + REGROW_SPEED * speed, 1.0);
            ShowStage();
        }

        // called once when a word from "Your Ancestor" was spoken calmly
        public void WordHeard()
        {
            Bloom = Math.Min(Bloom + WORD_BOOST, 1.0);
            ShowStage();
        }

        // Bloom 0-0.2 -> stage 1, 0.2-0.4 -> 2, 0.4-0.6 -> 3, 0.6-0.8 -> 4, 0.8-1 -> 5
        private void ShowStage()
        {
            int newStage = Math.Min((int)(Bloom * NUM_STAGES), NUM_STAGES - 1) + 1;
            if (newStage == Stage) return;              // only swap the image when the stage changes
            Stage = newStage;
            image.Source = stageImages[Stage - 1];
        }
    }
}
