using Microsoft.Kinect;
using System;
using System.ComponentModel;
using System.IO.Ports;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

// S3cR3T G4rD3N - SM3603 Final Project
// SOURCE LEGEND (used in the comments below)
// [CLASS]    copied from the SM3603 class examples (topic)
// [ADAPTED]  based on the SM3603 class examples or my Fl0w3R project, changed as described in the comment
// [ME]       written by me
// [AI]       written with Claude (Anthropic, https://claude.ai), reviewed and tested by me
// [WEB]      web page I used to understand the concept (further reading, not copied)

namespace S3cR3T_G4rD3N
{
    public partial class MainWindow : Window
    {
        // ===================== Kinect =====================

        // [CLASS] Topic 06 / T11 BodyFrameManager: sensor, body reader and the array for the bodies
        private KinectSensor sensor;
        private BodyFrameReader bodyFrameReader;
        private Body[] bodies;

        // [AI] the visitor = the tracked body closest to the sensor; null = nobody in front of the Kinect
        private Body visitor;
        private int framesWithoutVisitor = 0;
        private const int NOBODY_FRAMES = 30;      // 1 s without a body before the garden regrows, so a short
                                                   // tracking loss (e.g. while crouching) does not heal the garden

        // ===================== the garden =====================

        private Flower spaceFlower, silenceFlower, distanceFlower, patienceFlower, graspFlower;
        private Flower[] flowers;                   // the same five flowers, for loops

        // [ADAPTED] DispatcherTimer as in my Fl0w3R project; changed: here it runs the garden about 30 times per second
        // [WEB] https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatchertimer
        private DispatcherTimer gardenTimer;

        // ===================== rule: Distance =====================

        // [AI] how far the visitor's head is from the sensor, in metres ([CLASS] Topic 06 slide 17: camera space is in metres)
        // the numbers are first guesses: tune them with the Kinect
        private const float TOO_CLOSE = 1.6f;      // closer than this = bad
        private const float FAR_ENOUGH = 2.0f;     // further away than this = good; in between = neutral
        private float visitorDistance = 0;

        // ===================== rule: Patience =====================

        // [AI] how much the visitor moves: how far four joints moved since the last frame, added up and smoothed
        // the numbers are first guesses: tune them with the Kinect (the value is shown on screen)
        private const double STILL = 0.015;        // metres per frame: less = good
        private const double RESTLESS = 0.04;      // more = bad; in between = neutral
        private readonly JointType[] movementJoints = { JointType.Head, JointType.WristLeft, JointType.WristRight, JointType.SpineBase };
        private CameraSpacePoint[] lastPositions = new CameraSpacePoint[4];
        private ulong lastTrackingId = 0;          // to notice when another person becomes the visitor
        private double movement = 0;

        public MainWindow()
        {
            InitializeComponent();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // [AI] which drawing belongs to which rule: change the numbers (1-5) to swap the drawings
            spaceFlower = new Flower("Space", 1, flower0);   // small = good, arms spread = bad    (VGB, later step)
            silenceFlower = new Flower("Silence", 2, flower1);   // quiet = good, loud = bad           (Speech API, later step)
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
            sensor.Open();

            gardenTimer = new DispatcherTimer();
            gardenTimer.Interval = TimeSpan.FromMilliseconds(33);   // about 30 times per second, like the Kinect
            gardenTimer.Tick += GardenTimer_Tick;
            gardenTimer.Start();
        }

        // [AI] release the Kinect when the window closes
        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (bodyFrameReader != null) bodyFrameReader.Dispose();
            if (sensor != null) sensor.Close();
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

        // [ADAPTED] Topic 09 slide 58 (GetClosestBody); changed: uses the bodies array that is already filled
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

        // [AI] how much the visitor moved since the last frame (for the Patience flower)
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

        // [AI] distance between two points in metres (Pythagoras in 3D)
        private double Distance(CameraSpacePoint a, CameraSpacePoint b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            double dz = a.Z - b.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // [AI] Runs about 30 times per second: every flower checks its rule and opens or closes.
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
                silenceFlower.Update(false, false);     // rule follows in the Speech API step

                distanceFlower.Update(visitorDistance > FAR_ENOUGH, visitorDistance < TOO_CLOSE);
                patienceFlower.Update(movement < STILL, movement > RESTLESS);

                // [CLASS] Topic 06 slide 11: hand states (Open, Closed, Lasso, Unknown, NotTracked)
                // [AI] a fist = taking (bad); an open hand without a fist = giving (good); anything else = neutral
                bool fist = visitor.HandLeftState == HandState.Closed || visitor.HandRightState == HandState.Closed;
                bool openHand = visitor.HandLeftState == HandState.Open || visitor.HandRightState == HandState.Open;
                graspFlower.Update(openHand && !fist, fist);
            }
            // else: the visitor was lost for less than 1 s -> the flowers wait

            UpdateDebugText();
        }

        // [AI] Shows the measured values and the state of every flower in the top left corner
        private void UpdateDebugText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("D = hide   Esc = close");
            sb.AppendLine("Kinect: " + (sensor.IsAvailable ? "connected" : "NOT connected"));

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
            // [AI] Esc closes the full-screen window, D shows/hides the values
            if (e.Key == Key.Escape)
                Close();
            else if (e.Key == Key.D)
                debugText.Visibility = debugText.Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible;
        }
    }
}
