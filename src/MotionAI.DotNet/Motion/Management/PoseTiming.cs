namespace MotionAI.DotNet;

public static class PoseTiming
{
    static double Age(double at,double now)=>at<0?double.PositiveInfinity:Math.Max(0,now-at);
        public static bool Fresh(double now,double receipt,double sample,double capture,double timeout)
        {
            return receipt>=0&&sample>=0&&capture>=0&&sample<=receipt&&receipt<=now&&capture<=now
                &&Age(receipt,now)<Math.Max(.5,Math.Min(3,timeout))
                &&Age(capture,now)<.75&&receipt-sample<1.0&&Age(sample,now)<1.5;
        }
        public static double NextSampleDeadline(double due,double now,double interval)
        {
            if(now<due)return due;
            double next=due+(Math.Floor((now-due)/interval)+1)*interval;
            return next>now?next:now+interval;
        }
        public static int PendingDecision(bool fresh,double now,double received,double deadline,bool wasDeferred)
        {
            if(now-received>2.5)return 2;
            if(fresh)return wasDeferred&&now>deadline?2:1; // do not penalize decoding while ACKs stay fresh
            return now>=deadline?2:0;
        }
}
