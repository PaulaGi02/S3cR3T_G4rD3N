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
// [ADAPTED]  based on the SM3603 class examples or my earlier projects (Fl0w3R, Yuddi), changed as described in the comment
// [ME]      made by me
// [WEB]      web page I used to understand the concept (further reading, nothing copied)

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
        // [ME] the start screen: right hand up for 1 s = enter the garden; left hand up = the page about the work,
        // as long as the left hand stays up. The start screen comes back when the visitor has left.
        private const int HANDS_UP_FRAMES = 30;    // right hand up for 1 s = enter (so it does not happen by accident)
        private const int STATEMENT_FRAMES = 6;    // left hand up / down for 0.2 s = open / close the page (no flickering)
        private const int LEAVE_FRAMES = 300;      // 10 s without a visitor = back to the start screen (the garden heals in the meantime)
        private int handsUpFrames = 0;
        private int leftUpFrames = 0;

        // the garden 
        // [ME] all plants of the garden (30: every drawing three times), placed in BuildGarden
        private List<Flower> flowers = new List<Flower>();

        // [ME] the 6 drawings x 5 stages, loaded once and shared by all plants of the same kind
        private BitmapImage[][] drawings = new BitmapImage[6][];

        // [ADAPTED] DispatcherTimer as in my Fl0w3R project; changed: here it runs the garden about 30 times per second
        // [WEB] https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatchertimer
        private DispatcherTimer gardenTimer;

        // [ME] which rule belongs to which drawing: drawing 1, 3 and 5 = Space, 2 and 4 = Patience, 6 = Future (seedlings).
        // Grabbing has no drawing of its own any more: a grab plucks the plant at the hand (PluckFlower),
        // and the seedlings shrink. Swap the entries to give a rule to another drawing.
        private readonly Rule[] ruleOfDrawing = { Rule.Space, Rule.Patience, Rule.Space, Rule.Patience, Rule.Space, Rule.Future };

        // [ME] result of every rule in the current frame (index = rule), also shown in the debug text
        private bool[] ruleGood = new bool[4];
        private bool[] ruleBad = new bool[4];

        // rule Patience + standing still 
        // [ME] how much the visitor's body moves: how far the middle of the body (the SpineMid joint)
        // moved since the last frame, smoothed. Arm gestures (Big, Grab) do not move it, only walking and stepping.
        // the numbers are first guesses: tune them with the Kinect (the value is shown on screen)
        private const double STILL = 0.012;        // metres per frame: less = standing still -> the plants grow back to stage 3
        private const double RESTLESS = 0.02;      // more = walking around -> bad for the Patience plants; in between = neutral
        private CameraSpacePoint lastCentre;       // the middle of the body in the last frame
        private ulong lastTrackingId = 0;          // to notice when another person becomes the visitor
        private double movement = 0;

        // VGB gestures: rule Space, plucking, crouching 
        // [CLASS] Topic 09: gesture source (follows one body) and gesture reader
        private VisualGestureBuilderFrameSource vgbFrameSource;
        private VisualGestureBuilderFrameReader vgbFrameReader;

        // [ME] confidence of my gestures in the newest gesture frame (0 = no, 1 = sure), shown in the debug text.
        // Crouching and grabbing are in both databases: the first one (S3cR3T_Gestures) and the retrained one
        // (S3cR3T_Crouch, more varied recordings). A gesture counts when one of its two versions recognizes it.
        private float smallConfidence = 0;      // crouched, making yourself small (first database)
        private float bigConfidence = 0;        // arms spread wide, making yourself big
        private float grabConfidence = 0;       // reaching forward and pulling the hand back (first database)
        private float crouchConfidence = 0;     // crouching (second database)
        private float grab2Confidence = 0;      // grabbing (second database)
        private const float GESTURE_ON = 0.6f;  // above this a gesture counts as done

        // [ME] a grab is a short movement: when it is recognized, the Grasp rule stays "bad" for this many frames,
        // so even a quick grab lasts long enough for the plants to react (they need 5 frames in a row, see Flower.cs)
        private const int GRAB_HOLD_FRAMES = 15;   // 0.5 s
        private int grabHold = 0;
        private const double FLY_TIME = 1.6;       // [ME] seconds: a plucked plant flies out of the screen

        // [ME] every new grab plucks one plant. A grab only counts when it is recognized for GRAB_CONFIRM_FRAMES frames
        // in a row (a single jumpy frame does not pluck), and it is new when the value was low for GRAB_GAP_FRAMES frames
        // before (a flickering value does not pluck twice during one grab)
        private const int GRAB_CONFIRM_FRAMES = 2;
        private const int GRAB_GAP_FRAMES = 5;
        private int framesWithGrab = 0;
        private int framesWithoutGrab = GRAB_GAP_FRAMES;
        private int lastGrabFrames = 0;            // shown in the debug text: how many frames the last grab was recognized

        //  watering can
        // [ME] a drawn watering can waits at the right edge. The visitor takes it by holding a hand over it;
        // it follows the hand and pours the words of "Your Ancestor" instead of water; the plants under the stream grow.
        // Hand down below the hip = the can goes back.
        private const double CAN_HEIGHT = 230;           // pixels, height of the standing can
        private const double CAN_REST_X = 0.85;          // where the can waits: its middle as part of the screen width ...
        private const double CAN_REST_Y = 0.13;          // ... and of the screen height (measured with "right hand" in the debug text)
        private const double TAKE_RADIUS = 160;          // pixels: how close the hand has to come to the can
        private const int TAKE_FRAMES = 20;              // hand at the can for about 0.7 s = take it
        private const int RELEASE_FRAMES = 15;           // hand below the hip for 0.5 s = put it back
        private const double SPOUT_X = 498;              // the end of the spout in watering_can_pour.png (pixels of the drawing)
        private const double SPOUT_Y = 465;
        private const double STREAM_WIDTH = 70;          // pixels left and right of the spout that get water
        private const int POUR_FRAMES = 6;               // a new word drops out of the spout every 0.2 s
        private const double POUR_WORD_SIZE = 22;        // font size of the words from the can
        private const double POUR_WORD_FALL = 1.6;       // seconds: they fall faster than spoken words
        private BitmapImage canStanding;                 // the two drawings, loaded in LoadDrawings
        private BitmapImage canPouring;
        private bool canHeld = false;
        private JointType canHand;                       // the hand that holds the can
        private Point canPosition;                       // the middle of the can on the screen (smoothed)
        private int takeFrames = 0;
        private int releaseFrames = 0;
        private int pourFrames = 0;

        // [ME] crouching: VGB "Small" can drop out for a moment (while going down, or when standing closer),
        // so a recognized "Small" keeps the garden healing for this many frames
        private const int SMALL_HOLD_FRAMES = 30;  // 1 s
        private int smallHold = 0;

        // Speech API: words 
        // [CLASS] Topic 11: speech engine and the converted Kinect audio stream
        private SpeechRecognitionEngine recognizer;
        private KinectAudioStream kinectAudioStream;

        // [ME] words from Nynke Laverman - "Your Ancestor" (2021), https://nynkelaverman.nl/song/your-ancestor
        private readonly string[] ancestorWords = { "hello", "ancestor", "remember", "nature", "climate", "children", "future", "forgiveness", "understanding", "existence" };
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

            // [ADAPTED] Topic 09: gesture source (0 = no body yet), all gestures from
            // the gesture database, and a reader for the gesture frames
            // changed: my gesture database with my gestures Small, Big and Grab
            vgbFrameSource = new VisualGestureBuilderFrameSource(sensor, 0);
            VisualGestureBuilderDatabase vgbDb = new VisualGestureBuilderDatabase(@".\Gestures\S3cR3T_Gestures.gbd");
            vgbFrameSource.AddGestures(vgbDb.AvailableGestures);

            // [ME] a second gesture database with my retrained gestures "Small_Crouch" and "Grab2" (more varied recordings:
            // other distances, clothes, sensor height, and more counter-examples); the first database stays unchanged
            VisualGestureBuilderDatabase crouchDb = new VisualGestureBuilderDatabase(@".\Gestures\S3cR3T_Crouch.gbd");
            vgbFrameSource.AddGestures(crouchDb.AvailableGestures);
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

        // [ADAPTED] image loading from my Fl0w3R project; changed: 6 drawings x 5 stages, loaded once here and shared,
        // so plants of the same kind do not each load their own copy
        // [WEB] https://codemia.io/knowledge-hub/path/setting_wpf_image_source_in_code
        private void LoadDrawings()
        {
            for (int d = 0; d < 6; d++)
            {
                drawings[d] = new BitmapImage[5];
                for (int s = 0; s < 5; s++)
                    drawings[d][s] = new BitmapImage(new Uri($"pack://application:,,,/Assets/flower{d + 1}_{s + 1}.png"));
            }

            // [ME] the two watering can drawings: standing (waiting at the edge) and tilted (pouring)
            canStanding = new BitmapImage(new Uri("pack://application:,,,/Assets/watering_can.png"));
            canPouring = new BitmapImage(new Uri("pack://application:,,,/Assets/watering_can_pour.png"));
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
            // stop the speech engine first, otherwise it keeps reading the Kinect audio stream
            if (kinectAudioStream != null) kinectAudioStream.SpeechActive = false;
            if (recognizer != null) recognizer.RecognizeAsyncStop();

            if (bodyFrameReader != null) bodyFrameReader.Dispose();
            if (bodyIndexFrameReader != null) bodyIndexFrameReader.Dispose();
            if (vgbFrameReader != null) vgbFrameReader.Dispose();
            if (vgbFrameSource != null) vgbFrameSource.Dispose();
            if (sensor != null) sensor.Close();
        }

        // [ADAPTED] Topic 11, in one method; changes are described below
        // [WEB] https://learn.microsoft.com/en-us/previous-versions/office/developer/speech-technologies/hh362841(v=office.14)
        //       (Microsoft.Speech: a grammar from a Choices object)
        private void InitSpeech()
        {
            // [CLASS] the speech recognizer made for the Kinect (US English)
            RecognizerInfo kinectRecognizerInfo = FindKinectRecognizerInfo();
            if (kinectRecognizerInfo == null) return;    // no Kinect language pack: the garden works without words
            recognizer = new SpeechRecognitionEngine(kinectRecognizerInfo);

            // [ADAPTED] changed: my ten words from "Your Ancestor" (any one of them is recognized on its own)
            GrammarBuilder grammarBuilder = new GrammarBuilder();
            grammarBuilder.Culture = kinectRecognizerInfo.Culture;
            grammarBuilder.Append(new Choices(ancestorWords));
            recognizer.LoadGrammar(new Grammar(grammarBuilder));

            // [CLASS] Kinect audio (32 bit) -> KinectAudioStream (16 bit)
            IReadOnlyList<AudioBeam> audioBeamList = sensor.AudioSource.AudioBeams;
            System.IO.Stream audioStream = audioBeamList[0].OpenInputStream();
            kinectAudioStream = new KinectAudioStream(audioStream);
            kinectAudioStream.SpeechActive = true;
            recognizer.SetInputToAudioStream(kinectAudioStream,
                new SpeechAudioFormatInfo(EncodingFormat.Pcm, 16000, 16, 1, 32000, 2, null));

            // [CLASS] react to recognized words
            recognizer.SpeechRecognized += Recognizer_SpeechRecognized;

            // [CLASS] Topic 11: recognize words again and again, without blocking the program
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

            ShowFallingWord(e.Result.Text, random.Next(100, (int)wordCanvas.ActualWidth - 400), WORD_START_Y, WORD_SIZE, WORD_FALL);
            foreach (Flower f in flowers) f.WordHeard();
        }

        // [ME] shows a word as white text that sinks into the garden and fades:
        // spoken words fall from the top, the words from the watering can fall from its spout
        // [WEB] https://learn.microsoft.com/en-us/dotnet/framework/wpf/graphics-multimedia/property-animation-techniques-overview
        private void ShowFallingWord(string word, double x, double y, double size, double seconds)
        {
            TextBlock text = new TextBlock();
            text.Text = word;
            text.Foreground = Brushes.White;
            text.FontFamily = new FontFamily("Consolas");
            text.FontSize = size;
            Canvas.SetLeft(text, x);
            Canvas.SetTop(text, y);
            wordCanvas.Children.Add(text);

            // fall down to the soil (just above the bottom of the screen) and fade out at the same time
            TimeSpan duration = TimeSpan.FromSeconds(seconds);
            DoubleAnimation fall = new DoubleAnimation(y, wordCanvas.ActualHeight - 80, duration);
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
            // [WEB]  https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.imaging.writeablebitmap.writepixels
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
                crouchConfidence = 0;
                grab2Confidence = 0;
            }

            UpdateMovement();
        }

        // [ADAPTED] Topic 09 (GetClosestBody); changed: uses the bodies array that is already filled
        // [WEB] https://learn.microsoft.com/en-us/previous-versions/windows/kinect/dn799273(v=ieb.10) (Kinect body tracking)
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
        // changed: instead of showing the recognized gesture as text, the confidence of each of my gestures is stored.
        // CheckRules and GardenTimer_Tick decide when a gesture counts.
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
                    if (gesture.Name == "Small_Crouch") crouchConfidence = result.Confidence;
                    if (gesture.Name == "Grab2") grab2Confidence = result.Confidence;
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
        // [WEB] https://learn.microsoft.com/en-us/dotnet/api/system.math?view=net-11.0, https://en.wikipedia.org/wiki/Euclidean_distance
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

            // [ME] the visitor has been gone for 10 s: back to the start screen
            if (framesWithoutVisitor >= LEAVE_FRAMES)
            {
                startScreen.Visibility = Visibility.Visible;
                canHeld = false;                         // the watering can goes back for the next visitor
                return;
            }

            // [ME] making yourself small counts like not being there: the whole garden heals back to full bloom.
            // Crouching counts when either of my two crouch gestures recognizes it (Small or the newer Small_Crouch),
            // and it counts for SMALL_HOLD_FRAMES frames, so a short drop-out does not interrupt it
            if (visitor != null && Math.Max(smallConfidence, crouchConfidence) > GESTURE_ON) smallHold = SMALL_HOLD_FRAMES;
            else if (smallHold > 0) smallHold--;
            bool visitorIsSmall = smallHold > 0;

            if (framesWithoutVisitor >= NOBODY_FRAMES || visitorIsSmall)
            {
                // nobody there for 1 s, or the visitor makes themselves small: the garden heals
                foreach (Flower f in flowers) f.Regrow();
            }
            else if (visitor != null && !canHeld)
            {
                // [ME] while the visitor holds the watering can, nothing hurts the garden:
                // the rules (and plucking) are paused, so the visitor can walk around and water
                CheckRules();
                foreach (Flower f in flowers)
                    f.Update(ruleGood[(int)f.Rule], ruleBad[(int)f.Rule]);
            }
            // else: the visitor was lost for less than 1 s -> the flowers wait

            UpdateCan();
            UpdateDebugText();
        }

        // [ADAPTED] start mechanism from my Yuddi project (Assignment 2, ChooseDuration: left or right hand);
        // changed: right hand = enter the garden (held for 1 s, with a countdown); left hand = the page about the work
        // (artist statement and how it works), shown as long as the left hand stays up
        private void UpdateStartScreen()
        {
            if (visitor == null)
            {
                startStatus.Text = "Step in front of the garden, about 3 m away";
                handsUpFrames = 0;
                leftUpFrames = 0;
                ShowStatement(false);
                return;
            }

            bool leftUp = IsHandUp(JointType.HandLeft);
            bool rightUp = IsHandUp(JointType.HandRight);

            // left hand: the counter goes up while the hand is up and down while it is down (0 ... STATEMENT_FRAMES),
            // so the page opens and closes after 0.2 s and does not flicker when the hand is near the shoulder
            if (leftUp && !rightUp) leftUpFrames = Math.Min(leftUpFrames + 1, STATEMENT_FRAMES);
            else leftUpFrames = Math.Max(leftUpFrames - 1, 0);
            if (leftUpFrames == STATEMENT_FRAMES) ShowStatement(true);
            if (leftUpFrames == 0) ShowStatement(false);

            // right hand alone for HANDS_UP_FRAMES frames = enter the garden
            if (rightUp && !leftUp)
            {
                handsUpFrames++;
                int secondsLeft = (HANDS_UP_FRAMES - handsUpFrames) / 30 + 1;   // 30 frames = 1 s
                startStatus.Text = "Keep it up ... " + secondsLeft;
            }
            else
            {
                handsUpFrames = 0;
                startStatus.Text = (leftUp && rightUp) ? "Only one hand, please" : "Found you! Raise one hand.";
            }

            if (handsUpFrames >= HANDS_UP_FRAMES)
            {
                ShowStatement(false);
                startScreen.Visibility = Visibility.Collapsed;   // the garden appears
                handsUpFrames = 0;
                leftUpFrames = 0;
            }
        }

        // [ME] switches between the welcome page and the page about the work (artist statement + how it works)
        private void ShowStatement(bool show)
        {
            welcomePanel.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            startFlowers.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            statementPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        // [ADAPTED] IsHandUp from my Yuddi project; changed: camera space instead of screen space, and "up" means
        // above the shoulder instead of above the head: easier to hold while reading, and the hand stays inside
        // the Kinect picture ([CLASS] Topic 06: in camera space Y points up, so higher = bigger Y)
        private bool IsHandUp(JointType hand)
        {
            JointType shoulder = (hand == JointType.HandLeft) ? JointType.ShoulderLeft : JointType.ShoulderRight;
            return visitor.Joints[hand].Position.Y > visitor.Joints[shoulder].Position.Y;
        }

        // [ADAPTED] Topic 06 (CoordinateMapper, MapCameraPointToColorSpace);
        // changed: mapped into depth space (512 x 424) instead of colour space, because the shadow is the body index
        // picture in depth space, stretched over the whole window. So the hand lands exactly on the visitor's shadow.
        private Point HandOnScreen(JointType hand)
        {
            DepthSpacePoint p = sensor.CoordinateMapper.MapCameraPointToDepthSpace(visitor.Joints[hand].Position);
            return new Point(p.X / shadowBitmap.PixelWidth * ActualWidth, p.Y / shadowBitmap.PixelHeight * ActualHeight);
        }

        // [ME] a grab pulls out the plant closest to the grabbing hand: it flies away spinning
        // and the plant starts again as a bud
        private void PluckFlower()
        {
            // the grabbing hand = the higher hand (the other one usually hangs down)
            JointType hand = visitor.Joints[JointType.HandLeft].Position.Y > visitor.Joints[JointType.HandRight].Position.Y
                             ? JointType.HandLeft : JointType.HandRight;
            Point handPoint = HandOnScreen(hand);

            // [ME] a grab ends with the hand back at the chest. A hand above the shoulder means the arm was raised
            // (VGB sometimes takes a fast arm raise for a grab), for example on the way to the watering can
            if (IsHandUp(hand)) return;


            // a grab at the watering can (or while holding it) is about the can, it does not pluck a plant
            if (canHeld || Near(handPoint, new Point(CAN_REST_X * ActualWidth, CAN_REST_Y * ActualHeight))) return;
            double handX = handPoint.X;

            // the plant whose middle is closest to the hand, left/right only (all plants stand on the bottom edge).
            // Only the bigger plants in the middle and front rows: the tiny ones in the back would hardly be seen flying.
            Flower nearest = null;
            double nearestDistance = double.MaxValue;
            foreach (Flower f in flowers)
            {
                if (f.Stage == 1 || f.PlantImage.Opacity < 0.7) continue;   // a bud has nothing left to pull out
                double middle = Canvas.GetLeft(f.PlantImage) + f.PlantImage.Width / 2;
                if (Math.Abs(middle - handX) < nearestDistance)
                {
                    nearestDistance = Math.Abs(middle - handX);
                    nearest = f;
                }
            }
            if (nearest == null) return;

            FlyAway(nearest.PlantImage);
            nearest.Pluck();
        }

        // [ME] a copy of the plucked plant flies up and out of the screen, spinning, and fades out
        // (WPF animations started in code, like the falling words)
        // [WEB] https://learn.microsoft.com/en-us/dotnet/desktop/wpf/graphics-multimedia/transforms-overview (rotate and move with a TransformGroup)
        // [WEB] https://learn.microsoft.com/dotnet/desktop/wpf/graphics-multimedia/easing-functions (QuadraticEase: speeds up)
        private void FlyAway(Image plant)
        {
            Image copy = new Image();
            copy.Source = plant.Source;
            copy.Width = plant.Width;
            copy.Height = plant.Height;
            copy.Opacity = plant.Opacity;
            Canvas.SetLeft(copy, Canvas.GetLeft(plant));
            Canvas.SetTop(copy, wordCanvas.ActualHeight - plant.Height);   // the plant stands on the bottom edge
            wordCanvas.Children.Add(copy);

            // turn around its middle and move up and to one side; a mirrored plant stays mirrored
            RotateTransform spin = new RotateTransform(0);
            TranslateTransform move = new TranslateTransform(0, 0);
            TransformGroup transforms = new TransformGroup();
            if (plant.RenderTransform is ScaleTransform) transforms.Children.Add(new ScaleTransform(-1, 1));
            transforms.Children.Add(spin);
            transforms.Children.Add(move);
            copy.RenderTransformOrigin = new Point(0.5, 0.5);
            copy.RenderTransform = transforms;

            double side = random.Next(2) == 0 ? -1 : 1;                   // flies out to the left or to the right
            TimeSpan duration = TimeSpan.FromSeconds(FLY_TIME);
            DoubleAnimation up = new DoubleAnimation(0, -ActualHeight * 1.2, duration);
            up.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn };   // starts with a jerk, then speeds up
            DoubleAnimation fade = new DoubleAnimation(copy.Opacity, 0, duration);
            fade.Completed += (s, args) => wordCanvas.Children.Remove(copy);   // remove it when it is invisible

            spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, side * 540, duration));
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, side * ActualWidth * 0.5, duration));
            move.BeginAnimation(TranslateTransform.YProperty, up);
            copy.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // [ME] the watering can: waits at the edge, is taken by holding a hand over it, follows that hand and pours
        private void UpdateCan()
        {
            Point rest = new Point(CAN_REST_X * ActualWidth, CAN_REST_Y * ActualHeight);

            if (!canHeld)
            {
                PlaceCan(canStanding, rest);
                if (visitor == null) { takeFrames = 0; return; }

                // a hand over the can for TAKE_FRAMES frames = take it
                bool leftNear = Near(HandOnScreen(JointType.HandLeft), rest);
                bool rightNear = Near(HandOnScreen(JointType.HandRight), rest);
                takeFrames = (leftNear || rightNear) ? takeFrames + 1 : 0;
                if (takeFrames >= TAKE_FRAMES)
                {
                    canHeld = true;
                    canHand = rightNear ? JointType.HandRight : JointType.HandLeft;
                    canPosition = rest;
                    takeFrames = 0;
                }
                return;
            }

            if (visitor == null) { canHeld = false; return; }     // the visitor is gone: the can goes back

            // the can follows the hand, smoothed (70 % old + 30 % new position) so it does not shake
            Point hand = HandOnScreen(canHand);
            canPosition = new Point(0.7 * canPosition.X + 0.3 * hand.X, 0.7 * canPosition.Y + 0.3 * hand.Y);
            PlaceCan(canPouring, canPosition);

            // where the spout is on the screen
            double scale = canImage.Width / canPouring.PixelWidth;
            double spoutX = Canvas.GetLeft(canImage) + SPOUT_X * scale;
            double spoutY = Canvas.GetTop(canImage) + SPOUT_Y * scale;

            // the words of "Your Ancestor" trickle out of the spout instead of water
            pourFrames++;
            if (pourFrames % POUR_FRAMES == 0)
                ShowFallingWord(ancestorWords[random.Next(ancestorWords.Length)], spoutX + random.Next(-15, 16), spoutY,
                                POUR_WORD_SIZE, POUR_WORD_FALL);

            // the plants under the stream grow
            foreach (Flower f in flowers)
            {
                double middle = Canvas.GetLeft(f.PlantImage) + f.PlantImage.Width / 2;
                if (Math.Abs(middle - spoutX) < STREAM_WIDTH) f.Water();
            }

            // the hand below the hip for a moment = put the can back
            bool lowered = visitor.Joints[canHand].Position.Y < visitor.Joints[JointType.SpineBase].Position.Y;
            releaseFrames = lowered ? releaseFrames + 1 : 0;
            if (releaseFrames >= RELEASE_FRAMES)
            {
                canHeld = false;
                releaseFrames = 0;
            }
        }

        // [ME] shows one of the two watering can drawings with its middle at the given point (both at the same scale)
        private void PlaceCan(BitmapImage drawing, Point middle)
        {
            double scale = CAN_HEIGHT / canStanding.PixelHeight;
            canImage.Source = drawing;
            canImage.Width = drawing.PixelWidth * scale;
            canImage.Height = drawing.PixelHeight * scale;
            Canvas.SetLeft(canImage, middle.X - canImage.Width / 2);
            Canvas.SetTop(canImage, middle.Y - canImage.Height / 2);
        }

        // [ME] are two points on the screen close to each other (closer than TAKE_RADIUS left/right and up/down)?
        private bool Near(Point a, Point b)
        {
            return Math.Abs(a.X - b.X) < TAKE_RADIUS && Math.Abs(a.Y - b.Y) < TAKE_RADIUS;
        }

        // [ME] checks the rules once per frame.
        // bad: every kind of plant has its own rule (see Rule in Flower.cs)
        // good: the same for every plant: the visitor stands still and does nothing that is bad for this plant.
        //       Standing still only brings the plants back to stage 3 (Flower.cs); full bloom needs
        //       crouching, leaving, the words or the watering can.
        private void CheckRules()
        {
            ruleBad[(int)Rule.Space] = bigConfidence > GESTURE_ON;          // arms spread wide (my VGB gesture Big)
            ruleBad[(int)Rule.Patience] = movement > RESTLESS;              // walking around

            // [ME] grabbing: one of my two grab gestures (Grab or the retrained Grab2) recognizes it.
            // The plant is pulled out when the grab ENDS (the hand is back at the chest), and only if it was a real grab:
            // recognized for at least GRAB_CONFIRM_FRAMES frames, and new (low for GRAB_GAP_FRAMES frames before).
            // PluckFlower also checks that the hand ended below the shoulder (a fast arm raise is not a grab).
            bool grabbing = Math.Max(grabConfidence, grab2Confidence) > GESTURE_ON;
            if (grabbing)
            {
                framesWithGrab++;
            }
            else
            {
                if (framesWithGrab > 0)                // a grab has just ended
                {
                    if (framesWithGrab >= GRAB_CONFIRM_FRAMES && framesWithoutGrab >= GRAB_GAP_FRAMES) PluckFlower();
                    lastGrabFrames = framesWithGrab;
                    framesWithoutGrab = 0;             // start counting the gap to the next grab
                }
                framesWithGrab = 0;
                framesWithoutGrab++;
            }


            // after a grab the Grasp rule stays bad for GRAB_HOLD_FRAMES frames (for the seedlings)
            if (grabbing) grabHold = GRAB_HOLD_FRAMES;
            else if (grabHold > 0) grabHold--;
            ruleBad[(int)Rule.Grasp] = grabHold > 0;

            // the seedlings shrink with any bad behaviour (computed last, after the other three)
            ruleBad[(int)Rule.Future] = ruleBad[(int)Rule.Space] || ruleBad[(int)Rule.Patience] || ruleBad[(int)Rule.Grasp];

            bool still = movement < STILL;
            for (int r = 0; r < ruleGood.Length; r++)
                ruleGood[r] = still && !ruleBad[r];

            // the seedlings never grow from behaviour, only from the words, crouching, leaving or the watering can
            ruleGood[(int)Rule.Future] = false;
        }

        // [ME] shows the measured values and the result of every rule in the top left corner (key D)
        private void UpdateDebugText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("D = hide   Esc = close");
            sb.AppendLine("Kinect: " + (sensor.IsAvailable ? "connected" : "NOT connected"));
            sb.AppendLine(recognizer == null ? "speech: NO Kinect speech recognizer (language pack missing?)"
                                             : $"speech: last word {lastWordText}");

            if (visitor != null)
            {
                sb.AppendLine($"gestures: small {smallConfidence:0.00}   crouch {crouchConfidence:0.00}   big {bigConfidence:0.00}   grab {grabConfidence:0.00}   grab2 {grab2Confidence:0.00}");
                sb.AppendLine($"last grab: {lastGrabFrames} frames (plucks from {GRAB_CONFIRM_FRAMES})   crouching: {smallHold > 0}");
                sb.AppendLine($"hands up: left {IsHandUp(JointType.HandLeft)}   right {IsHandUp(JointType.HandRight)}");
                Point right = HandOnScreen(JointType.HandRight);
                sb.AppendLine($"right hand on screen: x {right.X / ActualWidth:0.00}  y {right.Y / ActualHeight:0.00}   watering can: {(canHeld ? "held" : "waiting")}");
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
