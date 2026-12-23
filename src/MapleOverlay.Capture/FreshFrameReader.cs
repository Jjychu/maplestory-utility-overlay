namespace MapleOverlay.Capture;

/// <summary>Captured frames waiting to be taken, oldest first. A frame is a handle its taker must discard.</summary>
internal interface IFrameQueue
{
    /// <summary>Takes the oldest waiting frame, or returns 0 if there is none.</summary>
    nint TryTakeNext();

    /// <summary>Gives a taken frame back, so Windows can fill its buffer again. Doesn't read its pixels.</summary>
    void Discard(nint frame);

    /// <summary>How long ago a taken frame was captured.</summary>
    TimeSpan AgeOf(nint frame);

    /// <summary>Forgets arrivals so far, so <see cref="WaitForArrival"/> waits for a new one.</summary>
    void ResetArrival();

    /// <summary>Sleeps until a frame arrives (true) or the time is up (false).</summary>
    bool WaitForArrival(TimeSpan timeout);
}

/// <summary>
/// Takes a frame that is fresh rather than one that has been waiting. Windows fills the few buffers of the frame pool
/// right after a read and then drops frames until one is given back, so what waits there at the next read is almost a
/// whole read interval old. The waiting frames are given back unread and the next one to arrive is taken.
/// </summary>
internal sealed class FreshFrameReader(TimeProvider time)
{
    /// <summary>The longest a read waits for a frame. A game drawing less often than this gets its waiting frame instead.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// A waiting frame this young is taken as it is: waiting would gain next to nothing, and at high read rates it
    /// would skip a frame that had only just arrived.
    /// </summary>
    public static readonly TimeSpan FreshAge = TimeSpan.FromMilliseconds(10);

    /// <param name="behind">
    /// The reads can't keep up with the asked rate: a waiting frame is taken at any age, so waiting never makes them
    /// slower still. With nothing waiting it waits all the same, as there is no frame to deliver yet.
    /// </param>
    /// <param name="waited">How much of the call was spent asleep.</param>
    /// <returns>A frame the caller must discard, or 0 if none was waiting and none arrived in time.</returns>
    public nint Take(IFrameQueue queue, bool behind, out TimeSpan waited)
    {
        waited = TimeSpan.Zero;
        queue.ResetArrival(); // before looking: a frame that arrives in between is seen by one or the other
        var newest = TakeNewest(queue);
        try
        {
            if (newest != 0 && (behind || queue.AgeOf(newest) <= FreshAge))
            {
                return newest;
            }

            // The newest frame is kept meanwhile (its buffer is one of two, so the next frame still has a place).
            var start = time.GetTimestamp();
            while (waited < MaxWait && queue.WaitForArrival(MaxWait - waited))
            {
                waited = time.GetElapsedTime(start);
                var next = TakeNewest(queue);
                if (next != 0)
                {
                    if (newest != 0)
                    {
                        queue.Discard(newest);
                    }
                    return next;
                }
                // The signal was for a frame already taken above: keep waiting.
            }
            waited = time.GetElapsedTime(start);
            return newest;
        }
        catch
        {
            if (newest != 0)
            {
                queue.Discard(newest);
            }
            throw;
        }
    }

    private static nint TakeNewest(IFrameQueue queue)
    {
        nint newest = 0;
        while (queue.TryTakeNext() is var next && next != 0)
        {
            if (newest != 0)
            {
                queue.Discard(newest);
            }
            newest = next;
        }
        return newest;
    }
}
