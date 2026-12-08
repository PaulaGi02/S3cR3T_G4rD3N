using Microsoft.Kinect;
using Microsoft.Speech.AudioFormat;
using Microsoft.Speech.Recognition;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using Microsoft.Kinect.VisualGestureBuilder;


// S3cR3T G4rD3N - SM3603 Final Project
// SOURCE LEGEND (used in the comments below)
// [CLASS]    copied from the SM3603 class examples (topic)
// [ADAPTED]  based on the SM3603 class examples or my Fl0w3R project, changed as described in the comment
// [ME]       written by me
// [WEB]      web page I used to understand the concept (further reading, not copied)

namespace S3cR3T_G4rD3N
{
    public partial class MainWindow : Window
    {
        // Kinect
        // [CLASS] Topic 06 / T11 BodyFrameManager: sensor, body reader and the array for the bodies
        private KinectSensor sensor;
        private BodyFrameReader bodyFrameReader;
        private Body[] bodies;

        // [ME] the visitor = the tracked body closest to the sensor; null = nobody in front of the Kinect
        private Body visitor;
        private int framesWithoutVisitor = 0;
        private const int NOBODY_FRAMES = 30;      // 1 s without a body before the garden regrows

        // shadow
        // [CLASS] Topic 05 (as in my Fl0w3R project): body index reader; bodyIndexData: 255 = background, 0-5 = a person
        private BodyIndexFrameReader bodyIndexFrameReader;
        private byte[] bodyIndexData;

        // [ADAPTED] Topic 03 / my Fl0w3R project: a WriteableBitmap filled from a pixel array;
        // changed: Bgra32 instead of Bgr32, so the background can be transparent (alpha = 0)
        private WriteableBitmap shadowBitmap;
        private byte[] shadowPixels;
        private const int BYTES_PER_PIXEL = 4;     // blue, green, red, alpha
        private const byte SHADOW_GRAY = 128;      // mid-gray; the Image in MainWindow.xaml adds 60 % opacity

        // start screen
        // [ME] the start screen waits until the visitor raises both hands, and comes back when the visitor has left
        private const int HANDS_UP_FRAMES = 30;    // both hands up for about 1 s = enter (so it does not happen by accident)
        private const int LEAVE_FRAMES = 300;       // 10 s without a visitor = back to the start screen for the next visitor
        private int handsUpFrames = 0;

        // the garden 
        // [ME] all plants of the garden (30: every drawing three times), placed in BuildGarden
        private List<Flower> flowers = new List<Flower>();

        // [ME] the 6 drawings x 5 stages, loaded once and shared by all plants of the same kind
        private BitmapImage[][] drawings = new BitmapImage[6][];

        // [ADAPTED] DispatcherTimer as in my Fl0w3R project; changed: here it runs the garden about 30 times per second
        // [WEB] https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatchertimer
        private DispatcherTimer gardenTimer;

        // [ME] which rule belongs to which drawing: drawing 1 = Space, 2 and 4 = Patience, 3 and 5 = Grasp,
        // 6 = Future (seedlings). Swap the entries to give a rule to another drawing.
        private readonly Rule[] ruleOfDrawing = { Rule.Space, Rule.Patience, Rule.Grasp, Rule.Patience, Rule.Grasp, Rule.Future };

        // [ME] result of every rule in the current frame (index = rule), also shown in the debug text
        private bool[] ruleGood = new bool[4];
        private bool[] ruleBad = new bool[4];

        // rule: Patience + standing still
        // [ME] how much the visitor's body moves: how far the middle of the body (the SpineMid joint)
        // moved since the last frame, smoothed. Arm gestures (Big, Grab) do not move it, only walking and stepping.
        // the numbers are first guesses: tune them with the Kinect (the value is shown on screen)
        private const double STILL = 0.012;        // metres per frame: less = standing still -> the plants grow back to stage 3
        private const double RESTLESS = 0.02;      // more = walking around -> bad for the Patience plants; in between = neutral
        private CameraSpacePoint lastCentre;       // the middle of the body in the last frame
        private ulong lastTrackingId = 0;          // to notice when another person becomes the visitor
        private double movement = 0;

        // VGB gestures: rules Space + Grasp
        // [CLASS] Topic 09: gesture source (follows one body) and gesture reader
        private VisualGestureBuilderFrameSource vgbFrameSource;
        private VisualGestureBuilderFrameReader vgbFrameReader;

        // [ME] confidence of my three gestures in the newest gesture frame (0 = no, 1 = sure), shown in the debug text
        private float smallConfidence = 0;      // crouched, making yourself small
        private float bigConfidence = 0;        // arms spread wide, making yourself big
        private float grabConfidence = 0;       // reaching forward and pulling the hand back
        private const float GESTURE_ON = 0.6f;  // above this a gesture counts as done

        // [ME] a grab is a short movement: when it is recognized, the Grasp rule stays "bad" for this many frames,
        // so even a quick grab lasts long enough for the plants to react (they need 5 frames in a row, see Flower.cs)
        private const int GRAB_HOLD_FRAMES = 15;   // 0.5 s
        private int grabHold = 0;

        // [ME] crouching: VGB "Small" can drop out for a moment (while going down, or when standing closer),
        // so a recognized "Small" keeps the garden healing for this many frames
        private const int SMALL_HOLD_FRAMES = 30;  // 1 s
        private int smallHold = 0;

        //Speech API: words 
        // [CLASS] Topic 11: speech engine and the converted Kinect audio stream
        private SpeechRecognitionEngine recognizer;
        private KinectAudioStream kinectAudioStream;

        // [ME] words from Nynke Laverman - "Your Ancestor" (2021), https://nynkelaverman.nl/song/your-ancestor
        private readonly string[] ancestorWords = { "hello", "ancestor", "remember", "nature", "climate", "children", "future", "forgivness", "understanding", "exsistance" };
        private const double WORD_CONFIDENCE = 0.6;   // below = probably not one of the words
        private string lastWordText = "-";            // shown in the debug text

        // [ME] falling words
        private const double WORD_SIZE = 40;          // font size
        private const double WORD_FALL = 4.0;         // seconds: the word sinks slowly into the soil
        private const double WORD_START_Y = 150;      // pixels from the top where a word appears
        private Random random = new Random();         // [ADAPTED] Random as in my Fl0w3R project (Topic 05)


        public MainWindow()
        {
            InitializeComponent();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LoadDrawings();
            BuildGarden();


            // [ADAPTED] Kinect setup from T11 (MainWindow.Window_Loaded and BodyFrameManager.BodyFrameReaderInit);
            // changed: no skeleton drawing, only the body data is used
            sensor = KinectSensor.GetDefault();
            bodyFrameReader = sensor.BodyFrameSource.OpenReader();
            bodyFrameReader.FrameArrived += BodyFrameReader_FrameArrived;
            bodies = new Body[sensor.BodyFrameSource.BodyCount];

            // [ADAPTED] Topic 09 : gesture source (0 = no body yet), all gestures from
            // the gesture database, and a reader for the gesture frames
            // changed: my gesture database with my gestures Small, Big and Grab
            vgbFrameSource = new VisualGestureBuilderFrameSource(sensor, 0);
            VisualGestureBuilderDatabase vgbDb = new VisualGestureBuilderDatabase(@".\Gestures\S3cR3T_Gestures.gbd");
            vgbFrameSource.AddGestures(vgbDb.AvailableGestures);
            vgbFrameReader = vgbFrameSource.OpenReader();
            vgbFrameReader.FrameArrived += VgbFrameReader_FrameArrived;

            // [ADAPTED] shadow setup from my Fl0w3R project (Topic 03 and 05); changed: Bgra32 bitmap shown in shadowImage
            FrameDescription bodyIndexDescription = sensor.BodyIndexFrameSource.FrameDescription;
            bodyIndexData = new byte[bodyIndexDescription.LengthInPixels];
            shadowPixels = new byte[bodyIndexDescription.LengthInPixels * BYTES_PER_PIXEL];
            shadowBitmap = new WriteableBitmap(bodyIndexDescription.Width, bodyIndexDescription.Height,
                                               96, 96, PixelFormats.Bgra32, null);
            shadowImage.Source = shadowBitmap;
            bodyIndexFrameReader = sensor.BodyIndexFrameSource.OpenReader();
            bodyIndexFrameReader.FrameArrived += BodyIndexFrameReader_FrameArrived;

            sensor.Open();
            InitSpeech();

            gardenTimer = new DispatcherTimer();
            gardenTimer.Interval = TimeSpan.FromMilliseconds(33);   // about 30 times per second, like the Kinect
            gardenTimer.Tick += GardenTimer_Tick;
            gardenTimer.Start();
        }

        // [ADAPTED] image loading from my Fl0w3R project; changed: 6 drawings x 5 stages, loaded once here and shared, so plants of the same kind do not each load their own copy
        // [WEB] https://codemia.io/knowledge-hub/path/setting_wpf_image_source_in_code
        private void LoadDrawings()
        {
            for (int d = 0; d < 6; d++)
            {
                drawings[d] = new BitmapImage[5];
                for (int s = 0; s < 5; s++)
                    drawings[d][s] = new BitmapImage(new Uri($"pack://application:,,,/Assets/flower{d + 1}_{s + 1}.png"));
            }
        }

        // [ME] the wild garden: 30 plants in four rows, back row first (it is drawn first, so it lies behind).
        // AddPlant(drawing 1-6, x = centre from 0 (left) to 1 (right), size = height as part of the screen height,
        //          mirrored, opacity). Back = small and dim, front = big and bright: that gives depth.
        private void BuildGarden()
        {
            // far back row: tiny and very dim
            AddPlant(2, 0.10, 0.26, false, 0.25);
            AddPlant(5, 0.26, 0.24, true, 0.25);
            AddPlant(1, 0.40, 0.30, false, 0.25);
            AddPlant(6, 0.47, 0.20, true, 0.25);
            AddPlant(3, 0.60, 0.28, false, 0.25);
            AddPlant(4, 0.75, 0.25, true, 0.25);
            AddPlant(1, 0.90, 0.27, true, 0.25);
            AddPlant(5, 0.99, 0.22, false, 0.25);

            // back row: small and dim
            AddPlant(3, 0.05, 0.40, false, 0.45);
            AddPlant(1, 0.21, 0.42, true, 0.45);
            AddPlant(6, 0.33, 0.30, false, 0.45);
            AddPlant(4, 0.52, 0.40, true, 0.45);
            AddPlant(5, 0.68, 0.38, false, 0.45);
            AddPlant(2, 0.86, 0.34, true, 0.45);
            AddPlant(3, 0.97, 0.36, true, 0.45);

            // middle row
            AddPlant(6, 0.04, 0.40, true, 0.70);
            AddPlant(5, 0.12, 0.55, true, 0.70);
            AddPlant(4, 0.30, 0.58, false, 0.70);
            AddPlant(2, 0.45, 0.50, false, 0.70);
            AddPlant(6, 0.62, 0.42, true, 0.70);
            AddPlant(1, 0.78, 0.58, false, 0.70);
            AddPlant(3, 0.88, 0.52, false, 0.70);

            // front row: big and bright, with two small plants in the gaps
            AddPlant(2, 0.03, 0.70, true, 1.0);
            AddPlant(6, 0.20, 0.52, false, 1.0);
            AddPlant(1, 0.40, 0.76, true, 1.0);
            AddPlant(3, 0.49, 0.32, true, 0.85);
            AddPlant(3, 0.57, 0.74, false, 1.0);
            AddPlant(4, 0.74, 0.70, true, 1.0);
            AddPlant(5, 0.83, 0.34, false, 0.85);
            AddPlant(5, 0.92, 0.72, false, 1.0);
        }



        // [ME] creates the Image for one plant, puts it on the garden canvas and creates its Flower
        private void AddPlant(int drawing, double x, double size, bool mirrored, double opacity)
        {
            Image image = new Image();
            image.Height = size * gardenCanvas.ActualHeight;
            image.Width = image.Height * 600 / 950;          // the drawings are 600 x 950 pixels
            image.Opacity = opacity;
            if (mirrored)
            {
                image.RenderTransformOrigin = new Point(0.5, 0.5);
                image.RenderTransform = new ScaleTransform(-1, 1);   // flip left/right
            }
            Canvas.SetLeft(image, x * gardenCanvas.ActualWidth - image.Width / 2);
            Canvas.SetBottom(image, 0);
            gardenCanvas.Children.Add(image);

            double speed = 0.8 + random.NextDouble() * 0.4;    // every plant grows at its own pace (0.8 - 1.2)
            flowers.Add(new Flower(ruleOfDrawing[drawing - 1], drawings[drawing - 1], image, speed));
        }


        // [ME] release the Kinect when the window closes
        private void Window_Closing(object sender, CancelEventArgs e)
        {
            // stopping speech engine first, otherwise it keeps reading the Kinect audio stream
            if (kinectAudioStream != null) kinectAudioStream.SpeechActive = false;
            if (recognizer != null) recognizer.RecognizeAsyncStop();

            if (bodyFrameReader != null) bodyFrameReader.Dispose();
            if (bodyIndexFrameReader != null) bodyIndexFrameReader.Dispose();
            if (vgbFrameReader != null) vgbFrameReader.Dispose();
            if (vgbFrameSource != null) vgbFrameSource.Dispose();
            if (sensor != null) sensor.Close();
        }

        // [ADAPTED] Topic 11, in one method; changes are described below
        private void InitSpeech()
        {
            // [CLASS] the speech recognizer made for the Kinect (US English)
            RecognizerInfo kinectRecognizerInfo = FindKinectRecognizerInfo(); 
            if (kinectRecognizerInfo == null) return;    
            recognizer = new SpeechRecognitionEngine(kinectRecognizerInfo);

            // [ADAPTED] changed: my words
            GrammarBuilder grammarBuilder = new GrammarBuilder();
            grammarBuilder.Culture = kinectRecognizerInfo.Culture;
            grammarBuilder.Append(new Choices(ancestorWords));
            recognizer.LoadGrammar(new Grammar(grammarBuilder));

            //[CLASS] Kinect audio (32 bit) -> KinectAudioStream (16 bit)
            IReadOnlyList<AudioBeam> audioBeamList = sensor.AudioSource.AudioBeams;
            System.IO.Stream audioStream = audioBeamList[0].OpenInputStream();
            kinectAudioStream = new KinectAudioStream(audioStream);
            kinectAudioStream.SpeechActive = true;
            recognizer.SetInputToAudioStream(kinectAudioStream,
                new SpeechAudioFormatInfo(EncodingFormat.Pcm, 16000, 16, 1, 32000, 2, null));

            // [CLASS] react to recognized words
            recognizer.SpeechRecognized += Recognizer_SpeechRecognized;

            // 6. [CLASS] slide 43: recognize words repeatedly and asynchronously
            recognizer.RecognizeAsync(RecognizeMode.Multiple);
        }

        // [CLASS] Topic 11
        private RecognizerInfo FindKinectRecognizerInfo()
        {
            var recognizers = SpeechRecognitionEngine.InstalledRecognizers();
            foreach (RecognizerInfo recInfo in recognizers)
            {
                // look at each recognizer info value to find the one that works for Kinect
                if (recInfo.AdditionalInfo.ContainsKey("Kinect"))
                {
                    string details = recInfo.AdditionalInfo["Kinect"];
                    if (details == "True" && recInfo.Culture.Name == "en-US")
                    {
                        // If we get here we have found the info we want to use
                        return recInfo;
                    }
                }
            }
            return null;
        }


        // [ADAPTED] Topic 11; changed: the confidence is checked, the word is shown, and every flower opens one stage
        private void Recognizer_SpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            lastWordText = $"{e.Result.Text}  (confidence {e.Result.Confidence:0.00})";

            if (e.Result.Confidence < WORD_CONFIDENCE) return;   // probably not one of the words: nothing is shown
            if (startScreen.Visibility == Visibility.Visible) return;   // [ME] words only count inside the garden

            ShowFallingWord(e.Result.Text);
            foreach (Flower f in flowers) f.WordHeard();
        }

        // [ME] shows a recognized word as white text that sinks slowly into the garden and fades
        // [WEB] https://learn.microsoft.com/en-us/dotnet/framework/wpf/graphics-multimedia/property-animation-techniques-overview
        private void ShowFallingWord(string word)
        {
            TextBlock text = new TextBlock();
            text.Text = word;
            text.Foreground = Brushes.White;
            text.FontFamily = new FontFamily("Consolas");
            text.FontSize = WORD_SIZE;


            // start at a random place near the top of the screen
            double startX = random.Next(100, (int)wordCanvas.ActualWidth - 400);
            Canvas.SetLeft(text, startX);
            Canvas.SetTop(text, WORD_START_Y);
            wordCanvas.Children.Add(text);

            // fall down to the soil (just above the bottom of the screen) and fade out at the same time
            TimeSpan duration = TimeSpan.FromSeconds(WORD_FALL);
            DoubleAnimation fall = new DoubleAnimation(WORD_START_Y, wordCanvas.ActualHeight - 80, duration);
            DoubleAnimation fade = new DoubleAnimation(1, 0, duration);
            fade.Completed += (s, args) => wordCanvas.Children.Remove(text);   // remove the word when it is invisible

            text.BeginAnimation(Canvas.TopProperty, fall);
            text.BeginAnimation(UIElement.OpacityProperty, fade);
        }



        // [CLASS] Topic 05 (same as in my Fl0w3R project): get the newest body index frame
        // [ADAPTED] pixel loop from my Fl0w3R project; changed: person = gray, everything else = transparent,
        // one loop over all pixels instead of x/y loops (no x/y position is needed here)
        private void BodyIndexFrameReader_FrameArrived(object sender, BodyIndexFrameArrivedEventArgs e)
        {
            using (BodyIndexFrame bodyIndexFrame = e.FrameReference.AcquireFrame())
            {
                if (bodyIndexFrame == null) return;
                bodyIndexFrame.CopyFrameDataToArray(bodyIndexData);
            }

            for (int i = 0; i < bodyIndexData.Length; i++)
            {
                bool isPerson = bodyIndexData[i] != 0xff;
                int p = i * BYTES_PER_PIXEL;
                shadowPixels[p] = SHADOW_GRAY;                          // blue
                shadowPixels[p + 1] = SHADOW_GRAY;                      // green
                shadowPixels[p + 2] = SHADOW_GRAY;                      // red
                shadowPixels[p + 3] = isPerson ? (byte)255 : (byte)0;   // alpha: person = visible, background = invisible
            }

            // [CLASS] Topic 03: show the pixel array on screen
            shadowBitmap.WritePixels(new Int32Rect(0, 0, shadowBitmap.PixelWidth, shadowBitmap.PixelHeight),
                                     shadowPixels, shadowBitmap.PixelWidth * BYTES_PER_PIXEL, 0);
        }


        // [CLASS] T11 BodyFrameManager.BodyFrameReader_FrameArrived: get the newest body data
        private void BodyFrameReader_FrameArrived(object sender, BodyFrameArrivedEventArgs e)
        {
            using (BodyFrame bodyFrame = e.FrameReference.AcquireFrame())
            {
                if (bodyFrame == null) return;
                bodyFrame.GetAndRefreshBodyData(bodies);
            }

            visitor = GetClosestBody();
            if (visitor == null) return;

            // [ADAPTED] Topic 09: the gesture source follows the visitor (the closest body);
            // changed: only set when the visitor changes, and then the old person's gesture values are cleared
            if (vgbFrameSource.TrackingId != visitor.TrackingId)
            {
                vgbFrameSource.TrackingId = visitor.TrackingId;
                smallConfidence = 0;
                bigConfidence = 0;
                grabConfidence = 0;
            }

            UpdateMovement();
        }


        // [ADAPTED] Topic 09 (GetClosestBody); changed: uses the bodies array that is already filled
        private Body GetClosestBody()
        {
            Body closestBody = null;
            foreach (Body b in bodies)
            {
                if (!b.IsTracked) continue;

                if (closestBody == null)
                    closestBody = b;
                else if (b.Joints[JointType.Head].TrackingState == TrackingState.Tracked &&
                         b.Joints[JointType.Head].Position.Z < closestBody.Joints[JointType.Head].Position.Z)
                    closestBody = b;
            }
            return closestBody;
        }

        // [ADAPTED] Topic 09: read the results of a gesture frame;
        // changed: instead of showing the recognized gesture as text, the confidence of each of my three gestures is stored. CheckRules decides when a gesture counts.
        private void VgbFrameReader_FrameArrived(object sender, VisualGestureBuilderFrameArrivedEventArgs e)
        {
            using (VisualGestureBuilderFrame vgbFrame = e.FrameReference.AcquireFrame())
            {
                if (vgbFrame == null) return;
                IReadOnlyDictionary<Gesture, DiscreteGestureResult> results = vgbFrame.DiscreteGestureResults;
                if (results == null) return;

                foreach (Gesture gesture in results.Keys)
                {
                    DiscreteGestureResult result = results[gesture];
                    if (gesture.Name == "Small") smallConfidence = result.Confidence;
                    if (gesture.Name == "Big") bigConfidence = result.Confidence;
                    if (gesture.Name == "Grab") grabConfidence = result.Confidence;
                }
            }
        }

        // [ME] how far the middle of the visitor's body moved since the last frame
        // (SpineMid = the joint in the middle of the back, so moving only the arms does not count)
        private void UpdateMovement()
        {
            CameraSpacePoint centre = visitor.Joints[JointType.SpineMid].Position;
            double moved = 0;
            if (visitor.TrackingId == lastTrackingId)           // only compare with the same person
                moved = Distance(centre, lastCentre);
            lastCentre = centre;
            lastTrackingId = visitor.TrackingId;

            // smoothing: 90 % old value + 10 % new value, so a single jumpy frame does not count much
            movement = 0.9 * movement + 0.1 * moved;
        }


        // [ME] distance between two points in metres (Pythagoras in 3D)
        private double Distance(CameraSpacePoint a, CameraSpacePoint b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            double dz = a.Z - b.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // [ME] Runs about 30 times per second: every flower checks its rule and opens or closes.
        private void GardenTimer_Tick(object sender, EventArgs e)
        {
            if (!sensor.IsAvailable) visitor = null;    // no Kinect connected: nobody can be there
            framesWithoutVisitor = (visitor == null) ? framesWithoutVisitor + 1 : 0;

            // [ME] start screen: the garden heals behind it and waits for the next visitor
            if (startScreen.Visibility == Visibility.Visible)
            {
                UpdateStartScreen();
                foreach (Flower f in flowers) f.Regrow();
                UpdateDebugText();
                return;
            }

            // [ME] the visitor has been gone for 3 s: back to the start screen
            if (framesWithoutVisitor >= LEAVE_FRAMES)
            {
                startScreen.Visibility = Visibility.Visible;
                return;
            }


            // [ME] making yourself small counts like not being there: the whole garden heals back to full bloom.
            // A recognized "Small" counts for SMALL_HOLD_FRAMES frames, so a short drop-out does not interrupt it
            if (visitor != null && smallConfidence > GESTURE_ON) smallHold = SMALL_HOLD_FRAMES;
            else if (smallHold > 0) smallHold--;
            bool visitorIsSmall = smallHold > 0;


            if (framesWithoutVisitor >= NOBODY_FRAMES || visitorIsSmall)
            {
                // nobody there for 1 s, or the visitor makes themselves small: the garden heals
                foreach (Flower f in flowers) f.Regrow();
            }

            else if (visitor != null)
            {
                CheckRules();
                foreach (Flower f in flowers)
                    f.Update(ruleGood[(int)f.Rule], ruleBad[(int)f.Rule]);
            }

            UpdateDebugText();
        }
        // [ADAPTED] start mechanism from my Yuddi project (Assignment 2, CheckRestart and ChooseDuration):
        // the status line tells the visitor what to do; both hands above the head for 2 s = enter the garden.
        private void UpdateStartScreen()
        {
            if (visitor == null)
            {
                startStatus.Text = "Step in front of the garden, about 3 m away";
                handsUpFrames = 0;
                return;
            }

            bool leftUp = IsHandUp(JointType.HandLeft);
            bool rightUp = IsHandUp(JointType.HandRight);

            if (leftUp && rightUp)
            {
                handsUpFrames++;
                int secondsLeft = (HANDS_UP_FRAMES - handsUpFrames) / 30 + 1;   // 30 frames = 1 s
                startStatus.Text = "Keep them up ... " + secondsLeft;
            }
            else
            {
                handsUpFrames = 0;
                startStatus.Text = (leftUp || rightUp) ? "Now the other hand too" : "Found you! Raise both hands above your head";
            }

            if (handsUpFrames >= HANDS_UP_FRAMES)
            {
                startScreen.Visibility = Visibility.Collapsed;   // the garden appears
                handsUpFrames = 0;
            }
        }

        // [ADAPTED] IsHandUp from my Yuddi project; changed: camera space instead of screen space
        // ([CLASS] Topic 06: in camera space Y points up, so a higher hand has a bigger Y than the head)
        private bool IsHandUp(JointType hand)
        {
            return visitor.Joints[hand].Position.Y > visitor.Joints[JointType.Head].Position.Y;
        }


        // [ME] checks the rules once per frame.
        // bad: every kind of plant has its own rule (see Rule in Flower.cs)
        // good: the same for every plant: the visitor stands still and does nothing that is bad for this plant.
        //       Standing still only brings the plants back to stage 3 (Flower.cs); full bloom needs
        //       crouching, leaving or the words.
        // [ME] checks the rules once per frame.
        // bad: every kind of plant has its own rule (see Rule in Flower.cs)
        // good: the same for every plant: the visitor stands still and does nothing that is bad for this plant.
        //       Standing still only brings the plants back to stage 3 (Flower.cs); full bloom needs
        //       crouching, leaving or the words.
        private void CheckRules()
        {
            ruleBad[(int)Rule.Space] = bigConfidence > GESTURE_ON;          // arms spread wide (my VGB gesture Big)
            ruleBad[(int)Rule.Patience] = movement > RESTLESS;              // walking around

            // grabbing (my VGB gesture Grab): a recognized grab counts as bad for GRAB_HOLD_FRAMES frames
            if (grabConfidence > GESTURE_ON) grabHold = GRAB_HOLD_FRAMES;
            else if (grabHold > 0) grabHold--;
            ruleBad[(int)Rule.Grasp] = grabHold > 0;

            // the seedlings shrink with any bad behaviour (computed last, after the other three)
            ruleBad[(int)Rule.Future] = ruleBad[(int)Rule.Space] || ruleBad[(int)Rule.Patience] || ruleBad[(int)Rule.Grasp];

            bool still = movement < STILL;
            for (int r = 0; r < ruleGood.Length; r++)
                ruleGood[r] = still && !ruleBad[r];

            // the seedlings never grow from behaviour, only from the words, crouching or leaving
            ruleGood[(int)Rule.Future] = false;
        }


        // [ME] Shows the measured values and the state of every flower in the top left corner
        private void UpdateDebugText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("D = hide   Esc = close");
            sb.AppendLine("Kinect: " + (sensor.IsAvailable ? "connected" : "NOT connected"));
            sb.AppendLine(recognizer == null ? "speech: NO Kinect speech recognizer (language pack missing?)"
                                             : $"speech: last word {lastWordText}");


            if (visitor != null)
            {
                sb.AppendLine($"gestures: small {smallConfidence:0.00}   big {bigConfidence:0.00}   grab {grabConfidence:0.00}");
                sb.AppendLine($"hands above head: left {IsHandUp(JointType.HandLeft)}   right {IsHandUp(JointType.HandRight)}");
            }
            else
            {
                sb.AppendLine("visitor: nobody" + (framesWithoutVisitor >= NOBODY_FRAMES ? " -> garden regrows" : ""));
            }
            sb.AppendLine();

            for (int r = 0; r < ruleGood.Length; r++)
                sb.AppendLine($"{(Rule)r,-9} {(ruleBad[r] ? "bad" : ruleGood[r] ? "good" : "neutral")}");


            debugText.Text = sb.ToString();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            // [ME] Esc closes the full-screen window, D shows/hides the values
            if (e.Key == Key.Escape)
                Close();
            else if (e.Key == Key.D)
                debugText.Visibility = debugText.Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible;
        }
    }
}
