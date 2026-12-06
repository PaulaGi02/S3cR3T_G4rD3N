// [CLASS] Topic 11: KinectAudioStream.cs from Canvas, unchanged except the namespace and the Level property
// Converts the Kinect audio (32-bit float) into the format the Speech API needs (16-bit integer).

namespace S3cR3T_G4rD3N
{
    using System;
    using System.IO;

    /// Wrapper Stream Class to Support 32->16bit conversion and support Speech call to Seek
    internal class KinectAudioStream : Stream
    {
        /// Holds the kinect audio stream, in 32-bit IEEE float format
        private Stream kinect32BitStream;

        /// Initializes a new instance of the <see cref="KinectAudioStream" /> class.
        /// <param name="input">Kinect audio stream</param>
        public KinectAudioStream(Stream input)
        {
            this.kinect32BitStream = input;
        }

        /// Gets or sets a value indicating whether speech recognition is active
        public bool SpeechActive { get; set; }

        // [ME] added: the loudest sample of the last block of audio, from 0 (silent) to 1 (maximum).
        // Used for the Silence plants, because the Speech API's own audio level (AudioLevelUpdated)
        // always stayed at 0 with the Kinect microphones.
        public float Level { get; private set; }

        /// CanRead property
        public override bool CanRead
        {
            get { return true; }
        }

        /// CanWrite property
        public override bool CanWrite
        {
            get { return false; }
        }

        /// CanSeek property
        public override bool CanSeek
        {
            // Speech does not call - but set value correctly
            get { return false; }
        }

        /// Position Property
        public override long Position
        {
            // Speech gets the position
            get { return 0; }
            set { throw new NotImplementedException(); }
        }

        /// Gets the length of the stream. Not implemented.
        public override long Length
        {
            get { throw new NotImplementedException(); }
        }

        /// Flush the stream. Not implemented.
        public override void Flush()
        {
            throw new NotImplementedException();
        }

        /// Stream Seek. Not implemented and always returns 0.
        /// <param name="offset">A byte offset relative to the origin parameter</param>
        /// <param name="origin">A value of type SeekOrigin indicating the reference point used to obtain the new position</param>
        /// <returns>Always returns 0</returns>
        public override long Seek(long offset, SeekOrigin origin)
        {
            // Even though CanSeek == false, Speech still calls seek. Return 0 to make Speech happy instead of NotImplementedException()
            return 0;
        }

        /// Set the length of the stream. Not implemented.
        /// <param name="value">Length of the stream</param>
        public override void SetLength(long value)
        {
            throw new NotImplementedException();
        }

        /// Write into the stream. Not implemented.
        /// <param name="buffer">Buffer to write</param>
        /// <param name="offset">Offset into the buffer</param>
        /// <param name="count">Number of bytes to write</param>
        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotImplementedException();
        }

        /// Read from the stream and convert from 32 bit IEEE float to 16 bit signed integer
        /// <param name="buffer">Input buffer</param>
        /// <param name="offset">Offset into buffer</param>
        /// <param name="count">Number of bytes to read</param>
        /// <returns>bytes read</returns>
        public override int Read(byte[] buffer, int offset, int count)
        {
            // Kinect gives 32-bit float samples. Speech asks for 16-bit integer samples.
            const int SampleSizeRatio = sizeof(float) / sizeof(short); // = 2. 

            // Speech reads at high frequency - allow some wait period between reads (in msec)
            const int SleepDuration = 50;

            // Allocate buffer for receiving 32-bit float from Kinect
            int readcount = count * SampleSizeRatio;
            byte[] kinectBuffer = new byte[readcount];

            int bytesremaining = readcount;

            // Speech expects all requested bytes to be returned
            while (bytesremaining > 0)
            {
                // If we are no longer processing speech commands, exit
                if (!this.SpeechActive)
                {
                    return 0;
                }

                int result = this.kinect32BitStream.Read(kinectBuffer, readcount - bytesremaining, bytesremaining);
                bytesremaining -= result;

                // Speech will read faster than realtime - wait for more data to arrive
                if (bytesremaining > 0)
                {
                    System.Threading.Thread.Sleep(SleepDuration);
                }
            }

            float loudest = 0;   // [ME] added for Level

            // Convert each float audio sample to short
            for (int i = 0; i < count / sizeof(short); i++)
            {
                // Extract a single 32-bit IEEE value from the byte array
                float sample = BitConverter.ToSingle(kinectBuffer, i * sizeof(float));

                // Make sure it is in the range [-1, +1]
                if (sample > 1.0f)
                {
                    sample = 1.0f;
                }
                else if (sample < -1.0f)
                {
                    sample = -1.0f;
                }


                if (Math.Abs(sample) > loudest) loudest = Math.Abs(sample);   // [ME] added for Level


                // Scale float to the range (short.MinValue, short.MaxValue] and then 
                // convert to 16-bit signed with proper rounding
                short convertedSample = Convert.ToInt16(sample * short.MaxValue);

                // Place the resulting 16-bit sample in the output byte array
                byte[] local = BitConverter.GetBytes(convertedSample);
                System.Buffer.BlockCopy(local, 0, buffer, offset + (i * sizeof(short)), sizeof(short));
            }

            Level = loudest;     // added for Level
            return count;
        }
    }
}
