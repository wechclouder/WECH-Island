using System;
using System.Threading;
using NAudio.Wave;

namespace WechIsland.Music;

/// <summary>Output-only WASAPI loopback; samples remain in RAM and are never recorded to disk.</summary>
internal sealed class LoopbackSpectrum : IDisposable
{
    private static readonly double[] Empty=new double[7];
    private WasapiLoopbackCapture? capture;
    private double[] bands=Empty;
    private int available;
    private DateTime retryAfter;
    private bool disposed;
    public double[] Bands=>(double[])(Volatile.Read(ref capture)!=null?Volatile.Read(ref bands):Empty).Clone();
    public bool Available=>Volatile.Read(ref capture)!=null&&Volatile.Read(ref available)!=0;
    public void Start()
    {
        if(disposed||capture!=null||DateTime.UtcNow<retryAfter)return;
        WasapiLoopbackCapture? candidate=null;
        try
        {
            candidate=new WasapiLoopbackCapture();
            var format=candidate.WaveFormat;
            var analyzer=new Analyzer(format);
            if(!analyzer.Supported){candidate.Dispose();retryAfter=DateTime.UtcNow.AddSeconds(10);return;}
            capture=candidate;
            candidate.DataAvailable+=(sender,args)=>{
                if(!ReferenceEquals(Volatile.Read(ref capture),candidate))return;
                var values=analyzer.Push(args.Buffer,args.BytesRecorded);
                if(values!=null&&ReferenceEquals(Volatile.Read(ref capture),candidate)){
                    Volatile.Write(ref bands,values);Volatile.Write(ref available,1);
                }
            };
            candidate.RecordingStopped+=(sender,args)=>{
                if(ReferenceEquals(Interlocked.CompareExchange(ref capture,null,candidate),candidate)){
                    Volatile.Write(ref available,0);Volatile.Write(ref bands,Empty);
                    retryAfter=DateTime.UtcNow.AddSeconds(3);
                    ThreadPool.QueueUserWorkItem(_=>{try{candidate.Dispose();}catch{}});
                }
            };
            candidate.StartRecording();
            Volatile.Write(ref available,1);
        }
        catch
        {
            capture=null;Volatile.Write(ref available,0);Volatile.Write(ref bands,Empty);
            try{candidate?.Dispose();}catch{}
            retryAfter=DateTime.UtcNow.AddSeconds(10);
        }
    }
    public void Stop()
    {
        var old=Interlocked.Exchange(ref capture,null);
        Volatile.Write(ref available,0);Volatile.Write(ref bands,Empty);
        if(old!=null)
        {
            try{old.StopRecording();}catch{}
            try{old.Dispose();}catch{}
        }
        retryAfter=DateTime.MinValue;
    }
    public void Dispose(){if(disposed)return;disposed=true;Stop();}

    internal sealed class Analyzer
    {
        private const int N=4096,Hop=2048;
        private static readonly double[] Edges={60,120,250,500,1000,2000,4000,8000};
        private readonly double[] ring=new double[N],re=new double[N],im=new double[N],window=new double[N],smoothed=new double[7];
        private readonly int channels,bytesPerSample,blockAlign,sampleRate;
        private readonly bool floating;
        private readonly int bits;
        private int write,count,hopCount;
        private readonly double windowSum;
        public bool Supported{get;}
        internal Analyzer(WaveFormat f)
        {
            channels=f.Channels;bits=f.BitsPerSample;bytesPerSample=(bits+7)/8;blockAlign=f.BlockAlign;sampleRate=f.SampleRate;
            var tag=f.Encoding;
            if(tag==WaveFormatEncoding.Extensible&&f is WaveFormatExtensible ex)
            {
                if(ex.SubFormat==new Guid("00000003-0000-0010-8000-00AA00389B71"))tag=WaveFormatEncoding.IeeeFloat;
                else if(ex.SubFormat==new Guid("00000001-0000-0010-8000-00AA00389B71"))tag=WaveFormatEncoding.Pcm;
            }
            floating=tag==WaveFormatEncoding.IeeeFloat;
            Supported=channels>=1&&channels<=32&&sampleRate>=16000&&sampleRate<=384000&&blockAlign>=channels*bytesPerSample&&
                ((floating&&(bits==32||bits==64))||(tag==WaveFormatEncoding.Pcm&&(bits==8||bits==16||bits==24||bits==32)));
            double total=0;for(int i=0;i<N;i++){window[i]=0.5-0.5*Math.Cos(2*Math.PI*i/(N-1));total+=window[i];}windowSum=total;
        }
        internal double[]? Push(byte[] data,int length)
        {
            if(!Supported)return null;
            length=Math.Min(length,data.Length);
            double[]? last=null;
            for(int pos=0;pos+blockAlign<=length;pos+=blockAlign)
            {
                // Explicit mono downmix of all output channels, no microphone input.
                double sample=0;for(int ch=0;ch<channels;ch++)sample+=Decode(data,pos+ch*bytesPerSample);
                sample=Math.Clamp(sample/channels,-1,1);
                ring[write]=sample;write=(write+1)&(N-1);
                if(count<N)count++;hopCount++;
                if(count==N&&hopCount>=Hop){hopCount=0;last=Transform();}
            }
            return last;
        }
        private double Decode(byte[] b,int i)
        {
            if(floating)
            {
                double v=bits==32?BitConverter.ToSingle(b,i):BitConverter.ToDouble(b,i);
                return double.IsFinite(v)?Math.Clamp(v,-1,1):0;
            }
            return bits switch{
                8=>(b[i]-128)/128.0,
                16=>BitConverter.ToInt16(b,i)/32768.0,
                24=>((b[i]|b[i+1]<<8|b[i+2]<<16)<<8>>8)/8388608.0,
                32=>BitConverter.ToInt32(b,i)/2147483648.0,
                _=>0
            };
        }
        private double[] Transform()
        {
            for(int i=0;i<N;i++){re[i]=ring[(write+i)&(N-1)]*window[i];im[i]=0;}
            for(int i=1,j=0;i<N;i++){
                int bit=N>>1;for(; (j&bit)!=0;bit>>=1)j^=bit;j^=bit;
                if(i<j){(re[i],re[j])=(re[j],re[i]);}
            }
            for(int len=2;len<=N;len<<=1){
                double angle=-2*Math.PI/len,wr0=Math.Cos(angle),wi0=Math.Sin(angle);
                for(int start=0;start<N;start+=len){
                    double wr=1,wi=0;
                    for(int j=0;j<len/2;j++){
                        int a=start+j,b=a+len/2;
                        double tr=wr*re[b]-wi*im[b],ti=wr*im[b]+wi*re[b];
                        re[b]=re[a]-tr;im[b]=im[a]-ti;re[a]+=tr;im[a]+=ti;
                        double next=wr*wr0-wi*wi0;wi=wr*wi0+wi*wr0;wr=next;
                    }
                }
            }
            var values=new double[7];double bin=sampleRate/(double)N;
            for(int band=0;band<7;band++){
                int lo=Math.Max(1,(int)Math.Ceiling(Edges[band]/bin)),hi=Math.Min(N/2-1,(int)Math.Ceiling(Edges[band+1]/bin)-1);
                double power=0;
                for(int i=lo;i<=hi;i++){double mag2=4*(re[i]*re[i]+im[i]*im[i])/(windowSum*windowSum);power+=mag2;}
                double db=10*Math.Log10(Math.Max(1e-16,power));
                double target=Math.Clamp((db+65)/57,0,1);
                double alpha=target>smoothed[band]?0.72:0.25;
                smoothed[band]+=(target-smoothed[band])*alpha;
                values[band]=smoothed[band];
            }
            return values;
        }
    }
}

