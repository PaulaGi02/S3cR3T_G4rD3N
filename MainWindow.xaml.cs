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

        // the garden 
        // [ME] all plants of the garden (30: every drawing three times), placed in BuildGarden
        private List<Flower> flowers = new List<Flower>();

        // [ME] the 6 drawings x 5 stages, loaded once and shared by all plants of the same kind
        private BitmapImage[][] drawings = new BitmapImage[6][];

        // [ME] which rule belongs to which drawing: drawing 1 = Space, 2 = Silence ... 6 = Future (seedlings).
        // Swap the entries to give a rule to another drawing.
        private readonly Rule[] ruleOfDrawing = { Rule.Space, Rule.Silence, Rule.Distance, Rule.Patience, Rule.Grasp, Rule.Future };

        // [ME] result of every rule in the current frame (index = rule), also shown in the debug text
        private bool[] ruleGood = new bool[6];
        private bool[] ruleBad = new bool[6];
        // the same five flowers, for loops

        // [ADAPTED] DispatcherTimer as in my Fl0w3R project; changed: here it runs the garden about 30 times per second
        // [WEB] https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatchertimer
        private DispatcherTimer gardenTimer;

        // rule: Distance
        // [ME] how far the visitor's head is from the sensor, in metres ([CLASS] Topic 06: camera space is in metres)
        private const float TOO_CLOSE = 2.4f;      // closer than this = bad (measured: visitor normally stands at about 3.3 m)
        private const float FAR_ENOUGH = 2.9f;     // further away than this = good; in between = neutral
        private float visitorDistance = 0;

        // rule: Patience
        // [ME] how much the visitor moves: how far four joints moved since the last frame, added up and smoothed
        private const double STILL = 0.09;         // metres per frame: less = good (measured: about 0.07 when standing still at 3.3 m)
        private const double RESTLESS = 0.15;      // more = bad (measured: 0.1 - 0.6 when moving); in between = neutral
        private readonly JointType[] movementJoints = { JointType.Head, JointType.WristLeft, JointType.WristRight, JointType.SpineBase };
        private CameraSpacePoint[] lastPositions = new CameraSpacePoint[4];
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


        //Speech API: rule Silence + words 

        // [CLASS] Topic 11: speech engine and the converted Kinect audio stream
        private SpeechRecognitionEngine recognizer;
        private KinectAudioStream kinectAudioStream;

        // [ME] words from Nynke Laverman - "Your Ancestor" (2021), https://nynkelaverman.nl/song/your-ancestor
        private readonly string[] ancestorWords = { "hello", "ancestor" };
        private const double WORD_CONFIDENCE = 0.6;   // below = probably not one of the words

        // [ME] loudness = the loudest sample from the Kinect microphones in percent (0 = silent, 100 = maximum),
        // measured in KinectAudioStream, smoothed: it jumps up at once and sinks slowly, so short pauses between loud words still count as loud
        // the numbers are first guesses: tune them with the Kinect (the value is shown on screen)
        private const double QUIET = 3;               // less = good
        private const double LOUD = 40;               // more = bad, and words do not count; in between = neutra
        private const double LOUDNESS_DECAY = 0.97;   // per frame: from loud to quiet in about 1.5 s
        private double loudness = 0;
        private string lastWordText = "-";            // shown in the debug text

        // [ME] falling words
        private const double WORD_START_Y = 150;      // pixels from the top 
        private const double WORD_SIZE_CALM = 40;     // font size of a calm word
        private const double WORD_SIZE_LOUD = 64;     // font size of a shouted word
        private const double WORD_FALL_CALM = 4.0;    // seconds: a calm word sinks slowly into the soil
        private const double WORD_FALL_LOUD = 0.8;    // seconds: a shouted word drops fast and vanishes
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

        // [ADAPTED] Topic 11; changed: confidence and loudness are checked, the word is shown, and a calm word lets flowers bloom one stage.
        // loudness still holds the level of the spoken word here, because it sinks slowly
        private void Recognizer_SpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            lastWordText = $"{e.Result.Text}  (confidence {e.Result.Confidence:0.00}, loudness {loudness:0})";

            if (e.Result.Confidence < WORD_CONFIDENCE) return;   // probably not one of the words: nothing is shown

            bool calm = loudness <= LOUD;                         // shouted: the garden does not open for commands
            ShowFallingWord(e.Result.Text, calm);
            if (calm)
                foreach (Flower f in flowers) f.WordHeard();
        }

        // [ME] shows a recognized word as white text that falls into the garden calm = sinks slowly into the soil and fades; shouted = bigger, drops fast and vanishes.
        // [WEB] https://learn.microsoft.com/en-us/dotnet/framework/wpf/graphics-multimedia/property-animation-techniques-overview
        private void ShowFallingWord(string word, bool calm)
        {
            TextBlock text = new TextBlock();
            text.Text = word;
            text.Foreground = Brushes.White;
            text.FontFamily = new FontFamily("Consolas");
            text.FontSize = calm ? WORD_SIZE_CALM : WORD_SIZE_LOUD;

            // start at a random place near the top of the screen
            double startX = random.Next(100, (int)wordCanvas.ActualWidth - 400);
            Canvas.SetLeft(text, startX);
            Canvas.SetTop(text, WORD_START_Y);
            wordCanvas.Children.Add(text);

            // fall down to the soil (just above the bottom of the screen) and fade out at the same time
            TimeSpan duration = TimeSpan.FromSeconds(calm ? WORD_FALL_CALM : WORD_FALL_LOUD);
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

            visitorDistance = visitor.Joints[JointType.Head].Position.Z;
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

        // [ME] how much the visitor moved since the last frame (for the Patience flower)
        private void UpdateMovement()
        {
            double moved = 0;
            for (int j = 0; j < movementJoints.Length; j++)
            {
                CameraSpacePoint p = visitor.Joints[movementJoints[j]].Position;
                if (visitor.TrackingId == lastTrackingId)       // only compare with the same person
                    moved += Distance(p, lastPositions[j]);
                lastPositions[j] = p;
            }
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

            // [ME] making yourself small counts like not being there: the whole garden heals back to full bloom
            bool visitorIsSmall = visitor != null && smallConfidence > GESTURE_ON;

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
            // [ME] loudness: sinks slowly, but jumps up at once when the Kinect microphones hear something louder
            loudness *= LOUDNESS_DECAY;
            if (kinectAudioStream != null)
                loudness = Math.Max(loudness, kinectAudioStream.Level * 100);


            UpdateDebugText();
        }

        // [ME] checks all six rules once per frame: good / bad / neither (= neutral, nothing changes)
        private void CheckRules()
        {
            // Space: [ME] my VGB gesture Big (arms spread) = bad.
            // Small is no longer part of this rule: making yourself small heals the whole garden (GardenTimer_Tick)
            ruleGood[(int)Rule.Space] = false;
            ruleBad[(int)Rule.Space] = bigConfidence > GESTURE_ON;

            ruleGood[(int)Rule.Silence] = loudness < QUIET;
            ruleBad[(int)Rule.Silence] = loudness > LOUD;

            ruleGood[(int)Rule.Distance] = visitorDistance > FAR_ENOUGH;
            ruleBad[(int)Rule.Distance] = visitorDistance < TOO_CLOSE;

            ruleGood[(int)Rule.Patience] = movement < STILL;
            ruleBad[(int)Rule.Patience] = movement > RESTLESS;

            // Grasp: [ME] my VGB gesture Grab = taking from the garden (bad); not grabbing = good
            // (replaces the hand states, which are not detected at 3.3 m)
            ruleBad[(int)Rule.Grasp] = grabConfidence > GESTURE_ON;
            ruleGood[(int)Rule.Grasp] = !ruleBad[(int)Rule.Grasp];

            // Future (seedlings): never grow from behaviour, only from calm words
            ruleGood[(int)Rule.Future] = false;
            ruleBad[(int)Rule.Future] = ruleBad[(int)Rule.Space] || ruleBad[(int)Rule.Silence] || ruleBad[(int)Rule.Distance]
                                        || ruleBad[(int)Rule.Patience] || ruleBad[(int)Rule.Grasp];
        }


        // [ME] Shows the measured values and the state of every flower in the top left corner
        private void UpdateDebugText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("D = hide   Esc = close");
            sb.AppendLine("Kinect: " + (sensor.IsAvailable ? "connected" : "NOT connected"));
            sb.AppendLine(recognizer == null ? "speech: NO Kinect speech recognizer (language pack missing?)"
                                             : $"speech: loudness {loudness:0.0}   last word: {lastWordText}");


            if (visitor != null)
            {
                sb.AppendLine($"visitor: distance {visitorDistance:0.00} m   movement {movement:0.000}");
                sb.AppendLine($"gestures: small {smallConfidence:0.00}   big {bigConfidence:0.00}   grab {grabConfidence:0.00}");
            }
            else
            {
                sb.AppendLine("visitor: nobody" + (framesWithoutVisitor >= NOBODY_FRAMES ? " -> garden regrows" : ""));
            }
            sb.AppendLine();

            for (int r = 0; r < 6; r++)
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
