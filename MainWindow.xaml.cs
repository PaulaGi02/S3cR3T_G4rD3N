using Microsoft.Kinect;
using Microsoft.Speech.AudioFormat;
using Microsoft.Speech.Recognition;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO.Ports;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Media.Animation;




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

        private Flower spaceFlower, silenceFlower, distanceFlower, patienceFlower, graspFlower;
        private Flower[] flowers;                   // the same five flowers, for loops

        // [ADAPTED] DispatcherTimer as in my Fl0w3R project; changed: here it runs the garden about 30 times per second
        // [WEB] https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatchertimer
        private DispatcherTimer gardenTimer;

        // rule: Distance

        // [ME] how far the visitor's head is from the sensor, in metres ([CLASS] Topic 06: camera space is in metres)
        // the numbers are first guesses: tune them with the Kinect
        private const float TOO_CLOSE = 1.6f;      // closer than this = bad
        private const float FAR_ENOUGH = 2.0f;     // further away than this = good; in between = neutral
        private float visitorDistance = 0;

        // rule: Patience 

        // [ME] how much the visitor moves: how far four joints moved since the last frame, added up and smoothed
        // the numbers are first guesses: tune them with the Kinect (the value is shown on screen)
        private const double STILL = 0.015;        // metres per frame: less = good
        private const double RESTLESS = 0.04;      // more = bad; in between = neutral
        private readonly JointType[] movementJoints = { JointType.Head, JointType.WristLeft, JointType.WristRight, JointType.SpineBase };
        private CameraSpacePoint[] lastPositions = new CameraSpacePoint[4];
        private ulong lastTrackingId = 0;          // to notice when another person becomes the visitor
        private double movement = 0;

        //Speech API: rule Silence + words 

        // [CLASS] Topic 11: speech engine and the converted Kinect audio stream
        private SpeechRecognitionEngine recognizer;
        private KinectAudioStream kinectAudioStream;

        // [ME] words from Nynke Laverman - "Your Ancestor" (2021), https://nynkelaverman.nl/song/your-ancestor
        private readonly string[] ancestorWords = { "hello", "ancestor" };
        private const double WORD_CONFIDENCE = 0.6;   // below = probably not one of the words

        // [ME] loudness (0 = silent, 100 = very loud), smoothed:
        // it jumps up and sinks slowly, so the short pauses between loud words still count as loud
        private const double QUIET = 15;              // less = good
        private const double LOUD = 50;               // more = bad, and words do not count; in between = neutral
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
            // [ME] which drawing belongs to which rule: change the numbers (1-5) to swap the drawings
            spaceFlower = new Flower("Space", 1, flower0);   // small = good, arms spread = bad
            silenceFlower = new Flower("Silence", 2, flower1);   // quiet = good, loud = bad 
            distanceFlower = new Flower("Distance", 3, flower2);   // far = good, close to the screen = bad
            patienceFlower = new Flower("Patience", 4, flower3);   // still = good, moving a lot = bad
            graspFlower = new Flower("Grasp", 5, flower4);   // open hands = good, fist = bad
            flowers = new Flower[] { spaceFlower, silenceFlower, distanceFlower, patienceFlower, graspFlower };

            // [ADAPTED] Kinect setup from T11 (MainWindow.Window_Loaded and BodyFrameManager.BodyFrameReaderInit);
            // changed: no skeleton drawing, only the body data is used
            sensor = KinectSensor.GetDefault();
            bodyFrameReader = sensor.BodyFrameSource.OpenReader();
            bodyFrameReader.FrameArrived += BodyFrameReader_FrameArrived;
            bodies = new Body[sensor.BodyFrameSource.BodyCount];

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

        // [ME] release the Kinect when the window closes
        private void Window_Closing(object sender, CancelEventArgs e)
        {
            // stopping speech engine first, otherwise it keeps reading the Kinect audio stream
            if (kinectAudioStream != null) kinectAudioStream.SpeechActive = false;
            if (recognizer != null) recognizer.RecognizeAsyncStop();

            if (bodyFrameReader != null) bodyFrameReader.Dispose();
            if (bodyIndexFrameReader != null) bodyIndexFrameReader.Dispose();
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

            // [ME] the audio level of the same stream, for the Silence flower
            // [WEB] https://msdn.microsoft.com/en-us/library/dd146751(v=office.14)
            recognizer.AudioLevelUpdated += Recognizer_AudioLevelUpdated;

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

        // [ME] Speech API reports audio level several times per second (0 = silent, 100 = very loud)
        private void Recognizer_AudioLevelUpdated(object sender, AudioLevelUpdatedEventArgs e)
        {
            if (e.AudioLevel > loudness) loudness = e.AudioLevel;   // jump up at once; GardenTimer_Tick lets it sink slowly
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

            if (framesWithoutVisitor >= NOBODY_FRAMES)
            {
                // nobody there for 1 s: the garden heals
                foreach (Flower f in flowers) f.Regrow();
            }
            else if (visitor != null)
            {
                spaceFlower.Update(false, false);       // rule follows in the VGB step
                silenceFlower.Update(loudness < QUIET, loudness > LOUD);

                distanceFlower.Update(visitorDistance > FAR_ENOUGH, visitorDistance < TOO_CLOSE);
                patienceFlower.Update(movement < STILL, movement > RESTLESS);

                // [CLASS] Topic 06: hand states (Open, Closed, Lasso, Unknown, NotTracked)
                // [ME] a fist = taking (bad); an open hand without a fist = giving (good); anything else = neutral
                bool fist = visitor.HandLeftState == HandState.Closed || visitor.HandRightState == HandState.Closed;
                bool openHand = visitor.HandLeftState == HandState.Open || visitor.HandRightState == HandState.Open;
                graspFlower.Update(openHand && !fist, fist);
            }
            // else: the visitor was lost for less than 1 s -> the flowers wait
            loudness *= LOUDNESS_DECAY; // the measured loudness sinks slowly

            UpdateDebugText();
        }

        // [ME] Shows the measured values and the state of every flower in the top left corner
        private void UpdateDebugText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("D = hide   Esc = close");
            sb.AppendLine("Kinect: " + (sensor.IsAvailable ? "connected" : "NOT connected"));
            sb.AppendLine(recognizer == null ? "speech: NO Kinect speech recognizer (language pack missing?)"
                                             : $"speech: loudness {loudness:0}   last word: {lastWordText}");


            if (visitor != null)
            {
                sb.AppendLine($"visitor: distance {visitorDistance:0.00} m   movement {movement:0.000}");
                sb.AppendLine($"hands: left {visitor.HandLeftState}   right {visitor.HandRightState}");
            }
            else
            {
                sb.AppendLine("visitor: nobody" + (framesWithoutVisitor >= NOBODY_FRAMES ? " -> garden regrows" : ""));
            }
            sb.AppendLine();

            foreach (Flower f in flowers)
                sb.AppendLine($"{f.Name,-9} bloom {f.Bloom:0.00}   stage {f.Stage}");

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
