sampler2D input : register(s0);
float strength : register(c0);
float pulse : register(c1);
float ripplePhase : register(c2);
float2 rippleCenter : register(c3);
float4 main(float2 uv : TEXCOORD0) : COLOR0 {
    float2 p = uv - 0.5;
    float2 a = abs(p) * 2.0;
    float rim = saturate(max(a.x*a.x*a.x,a.y*a.y*a.y));
    float2 warp = p * (0.014 + rim * 0.115) * (strength+min(pulse,0.25)*0.12);
    float2 rp=uv-rippleCenter; float ring=saturate(1.0-abs(length(rp)-ripplePhase)*15.0); warp += rp*ring*(1.0-ripplePhase)*0.035; float2 q = saturate(uv+warp);
    float2 chroma = p * rim * strength * 0.004;
    float4 base = tex2D(input,q);
    float red = tex2D(input,saturate(q+chroma)).r;
    float blue = tex2D(input,saturate(q-chroma)).b;
    return float4(red,base.g,blue,base.a);
}

