using System;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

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
        private Flower[] flowers;

        // [ADAPTED] DispatcherTimer as in my Fl0w3R project; changed: here it runs the garden about 30 times per second
        // [WEB] https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatchertimer
        private DispatcherTimer gardenTimer;

        // [ME] TEST MODE, step 1 only: the keyboard replaces the sensors, so the flower logic
        // can be tested without the Kinect. Steps 2-4 replace these with the real rules.
        // testState per flower: 0 = neutral, 1 = good behaviour, 2 = bad behaviour
        private int[] testState = new int[5];
        private bool testNobodyThere = false;
        private readonly string[] testStateNames = { "neutral", "good", "bad" };

        public MainWindow()
        {
            InitializeComponent();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // [ME] Which drawing belongs to which rule: change the numbers (1-5) to swap the drawings.
            flowers = new Flower[]
            {
                new Flower("Space",    1, flower0),   // small = good, arms spread = bad    (VGB, step 3)
                new Flower("Silence",  2, flower1),   // quiet = good, loud = bad           (Speech API, step 4)
                new Flower("Distance", 3, flower2),   // far = good, close to screen = bad  (body, step 2)
                new Flower("Patience", 4, flower3),   // still = good, moving a lot = bad   (body, step 2)
                new Flower("Grasp",    5, flower4),   // open hands = good, fist = bad      (body, step 2)
            };

            gardenTimer = new DispatcherTimer();
            gardenTimer.Interval = TimeSpan.FromMilliseconds(33);   // about 30 times per second, like the Kinect
            gardenTimer.Tick += GardenTimer_Tick;
            gardenTimer.Start();
        }

        // [ME] Runs about 30 times per second: every flower checks its rule and opens or closes.
        private void GardenTimer_Tick(object sender, EventArgs e)
        {
            for (int i = 0; i < flowers.Length; i++)
            {
                if (testNobodyThere)
                    flowers[i].Regrow();
                else
                    flowers[i].Update(testState[i] == 1, testState[i] == 2);
            }

            UpdateDebugText();
        }

        // [ME] Shows the state of every flower in the top left corner
        private void UpdateDebugText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("TEST MODE   1-5 = change rule   W = calm word   N = nobody there   D = hide   Esc = close");
            sb.AppendLine(testNobodyThere ? "nobody there -> garden regrows" : "visitor there");
            sb.AppendLine();

            for (int i = 0; i < flowers.Length; i++)
            {
                Flower f = flowers[i];
                sb.AppendLine($"{i + 1} {f.Name,-9} {testStateNames[testState[i]],-8} bloom {f.Bloom:0.00}   stage {f.Stage}");
            }

            debugText.Text = sb.ToString();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            // [ME] Esc closes the full-screen window, D shows/hides the values
            if (e.Key == Key.Escape)
                Close();
            else if (e.Key == Key.D)
                debugText.Visibility = debugText.Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible;

            // [ME] TEST MODE keys
            else if (e.Key >= Key.D1 && e.Key <= Key.D5)
            {
                int i = e.Key - Key.D1;                       // key 1 -> flower 0 ... key 5 -> flower 4
                testState[i] = (testState[i] + 1) % 3;        // neutral -> good -> bad -> neutral
            }
            else if (e.Key == Key.W)
            {
                foreach (Flower f in flowers) f.WordHeard();
            }
            else if (e.Key == Key.N)
            {
                testNobodyThere = !testNobodyThere;
            }
        }
    }
}
