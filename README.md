S3cR3T G4rD3N
SM3603 Final Project - Interactive installation with Kinect v2

ABOUT

S3cR3T G4rD3N is a hidden garden of 30 hand-drawn plants that
feels how the visitor treats it. Taking up space, walking around
and pulling out plants make the garden close. Standing still,
crouching down, watering it and speaking words from Nynke
Laverman's "Your Ancestor" make it open again. Damage is fast,
recovery is slow.
 
The visitor's body is the controller: body tracking, the body
index image (the visitor's gray shadow), my own Visual Gesture
Builder gestures and the Speech API.

HOW TO RUN

1. Extract the zip file first (do not run it from inside the zip).
2. Plug in the Kinect and wait until its lights are on.
3. Run: S3cR3T_G4rD3N\S3cR3T_G4rD3N\bin\Debug\net472\S3cR3T_G4rD3N.exe
4. Windows SmartScreen may show "Windows protected your PC"
  because the app is not signed. Click "More info" -> "Run anyway".
 
Keys:  Esc = close the program
      D   = show / hide the measured values (top left corner)
 
To build from source: open S3cR3T_G4rD3N.sln in Visual Studio,
Build -> Rebuild Solution, then press F5. The gesture databases
(Gestures), the VGB machine learning DLLs (vgbtechs) and
Kinect20.VisualGestureBuilder.dll are copied next to the .exe
automatically. The images are built into the .exe.
 

SETUP

- Put the Kinect on the floor, facing the
 visitor. The gestures were trained at this height
- The visitor stands about 3 m in front of the sensor, with the
 whole body visible.
- Speech works best in a quiet room. At 3 m the words must be
 spoken clearly and a bit louder than normal.
 

HOW TO USE

Start screen
- Raise your LEFT hand and keep it up: the artist statement and
 the guide appear. Lower it to close the page.
- Raise your RIGHT hand for 1 second: you enter the garden.
- The QR code leads to "Your Ancestor" on Spotify.
 
In the garden
- Spread your arms or walk around: the plants close.
- Pull out a plant: reach for it, then pull your hand back to your
 chest, quick and confident. The plant flies away.
- Stand still: the plants slowly grow back (to the middle stage).
- Crouch down: the whole garden blooms again.
- Watering can (top right): hold your hand at it for a moment to
 take it, move it over the plants to water them, lower your arm
 below the hip to put it back.
- Say one of the ten words: hello, ancestor, remember, nature,
 climate, children, future, forgiveness, understanding, existence.
 The word falls into the garden and every plant opens one stage.
- Leave: the garden heals. After 10 seconds without a visitor the
 start screen comes back.
 

FILES

MainWindow.xaml          start screen, garden layers, shadow
MainWindow.xaml.cs       Kinect, gestures, speech, rules, plucking,
                        watering can, start screen logic
Flower.cs                one plant: its stage (1-5) and its rule
KinectAudioStream.cs     class code (Topic 11), unchanged
Gestures\S3cR3T_Gestures.gbd   my gestures Small, Big, Grab
Gestures\S3cR3T_Crouch.gbd     my retrained gestures Small_Crouch, Grab2
Assets\                  my drawings (flower1_1 ... flower6_5),
                        watering can, icons, QR code
vgbtechs\, Kinect20.VisualGestureBuilder.dll
                        VGB runtime files from the Kinect SDK
                        (Redist\VGB\x86)
 
