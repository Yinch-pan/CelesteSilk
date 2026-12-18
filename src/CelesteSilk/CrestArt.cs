using System.IO;
using UnityEngine;

namespace CelesteSilk
{
    // The inventory crossfades between two differently sized renderers.
    // Generate their masks once, leaving the embedded illustration intact.
    internal sealed class CrestArt
    {
        internal readonly Sprite Icon, Silhouette, Glow, Orb;
        const int Side=384, Pad=40;

        static Texture2D Load(string name)
        {
            using var resource=typeof(CrestArt).Assembly.GetManifestResourceStream("CelesteSilk."+name+".png")
                ?? throw new InvalidDataException("Missing artwork: "+name);
            using var buffer=new MemoryStream();
            resource.CopyTo(buffer);
            var image=new Texture2D(2,2,TextureFormat.RGBA32,true);
            if(!image.LoadImage(buffer.ToArray())) throw new InvalidDataException("Invalid artwork: "+name);
            image.wrapMode=TextureWrapMode.Clamp;
            return image;
        }

        internal CrestArt(ToolCrest template)
        {
            // Keep the HUD's silk orb frame independent of the inventory art.
            var hud=Load("Summit");
            try { Orb=MakeOrb(hud); }
            finally { Object.Destroy(hud); }

            var image=Load("SnowPeak");
            // Leave room above the star for the tool. The hollow between the
            // ridges is centred at 36% from the bottom of SnowPeak.png.
            const float pivot=.55f;
            float height=Height(template.CrestSprite);
            var mask=new Color32[Side*Side];
            for(int y=0;y<Side;y++)
            for(int x=0;x<Side;x++)
            {
                Color sample=image.GetPixelBilinear((x+.5f)/Side,(y+.5f)/Side);
                mask[y*Side+x]=new Color32(255,255,255,(byte)(255*sample.a));
            }
            Icon=MakeSprite(image,height,"Madeline",pivot);
            Silhouette=MakeSprite(Texture(mask,Side),Height(template.CrestSilhouette),"Madeline silhouette",pivot);

            // Neutral glow matches the unselected white cutout.
            const int full=Side+Pad*2;
            var alpha=new float[full*full];
            for(int y=0;y<Side;y++)
            for(int x=0;x<Side;x++)
                alpha[(y+Pad)*full+x+Pad]=mask[y*Side+x].a/255f;
            var blurred=(float[])alpha.Clone();
            var scratch=new float[alpha.Length];
            for(int pass=0;pass<3;pass++)
            {
                Blur(blurred,scratch,full,1,full);
                Blur(scratch,blurred,full,full,1);
            }
            var glow=new Color32[alpha.Length];
            for(int i=0;i<alpha.Length;i++)
                glow[i]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01(blurred[i]*(1.7f-1.35f*alpha[i]))));
            Glow=MakeSprite(Texture(glow,full),Height(template.CrestGlow)*full/Side,"Madeline glow",(pivot*Side+Pad)/full);
        }

        // Fit the icon's round socket around the live silk orb. Only shorten
        // the peak and pendant beyond the circle to clear the neighbouring HUD.
        static Sprite MakeOrb(Texture2D icon)
        {
            const int side=100, scale=4, n=side*scale;
            var pixels=new Color32[n*n];
            for(int y=0;y<n;y++)
            for(int x=0;x<n;x++)
            {
                float dx=(x+.5f)/scale-side/2,dy=(y+.5f)/scale-side/2;
                float v=dy+Mathf.Max(0,dy-21)*1.08f+Mathf.Min(0,dy+21)*.68f;
                // Socket centre and radius in normalized Summit.png coordinates.
                var ink=icon.GetPixelBilinear(.5f+dx*.0087f,.413f+v*.0087f);
                if(ink.a<.03f) continue;
                float light=Mathf.Clamp01(ink.grayscale*1.85f);
                var silver=Color.Lerp(new Color(.16f,.14f,.20f),Color.white,light);
                silver.a=ink.a;
                pixels[y*n+x]=silver;
            }
            // The inventory's hairlines are subpixel at HUD scale. Widen
            // each highlight slightly before generating the mip chain.
            var lines=(Color32[])pixels.Clone();
            for(int i=n;i<lines.Length-n;i++)
            {
                var c=lines[i];
                if(c.a<128) continue;
                byte max=System.Math.Max(System.Math.Max(lines[i-1].r,lines[i+1].r),
                    System.Math.Max(lines[i-n].r,lines[i+n].r));
                if(max>c.r) pixels[i]=new Color32(max,max,max,c.a);
            }
            return MakeSprite(Texture(pixels,n),side/SummitHud.Units,"Madeline orb");
        }
        static void Blur(float[] src,float[] dst,int n,int stride,int line)
        {
            const int radius=12;
            for(int row=0;row<n;row++)
            {
                int start=row*line;
                float sum=0;
                for(int x=-radius;x<n;x++)
                {
                    if(x+radius<n) sum+=src[start+(x+radius)*stride];
                    if(x>radius) sum-=src[start+(x-radius-1)*stride];
                    if(x>=0) dst[start+x*stride]=sum/(2*radius+1);
                }
            }
        }
        static float Height(Sprite s) => s.rect.height/s.pixelsPerUnit;
        static Texture2D Texture(Color32[] pixels,int n)
        {
            var t=new Texture2D(n,n,TextureFormat.RGBA32,true);
            t.SetPixels32(pixels);
            return t;
        }
        static Sprite MakeSprite(Texture2D t,float height,string name,float pivotY=.5f)
        {
            t.name=name; t.wrapMode=TextureWrapMode.Clamp; t.filterMode=FilterMode.Trilinear;
            t.Apply(true,true);
            var result=Sprite.Create(t,new Rect(0,0,t.width,t.height),new Vector2(.5f,pivotY),t.height/height,0,SpriteMeshType.FullRect);
            result.name=name;
            return result;
        }
        internal void Dispose()
        {
            foreach(var s in new[]{Icon,Silhouette,Glow,Orb})
                if(s!=null) { Object.Destroy(s.texture); Object.Destroy(s); }
        }
    }
}
