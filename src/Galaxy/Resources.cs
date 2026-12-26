namespace Voidwright;

public static partial class Generator
{
    readonly record struct ResourceBlob(double X, double Y, double InvTwoSigmaSq, double Weight);

    sealed class ResourceField
    {
        readonly ResourceBlob[] metals;
        readonly ResourceBlob[] hydrogen;
        readonly ResourceBlob[] rare;
        readonly ResourceBlob[] organics;

        public ResourceField(Settings s)
        {
            var rng = Stream(s, 0x52455343);
            metals = MakeLayer(rng, s.Radius, 6);
            hydrogen = MakeLayer(rng, s.Radius, 5);
            rare = MakeLayer(rng, s.Radius, 6);
            organics = MakeLayer(rng, s.Radius, 5);
        }

        static ResourceBlob[] MakeLayer(Stream64 rng, double radius, int count)
        {
            var blobs = new ResourceBlob[count];
            for (int i = 0; i < count; i++)
            {
                var (x, y) = Disc(rng, radius * 0.9);
                double sigma = radius * (0.16 + 0.20 * rng.Next());
                double weight = 0.65 + 0.85 * rng.Next();
                blobs[i] = new ResourceBlob(x, y, 1.0 / (2.0 * sigma * sigma), weight);
            }
            return blobs;
        }

        static double Eval(ResourceBlob[] layer, double x, double y)
        {
            double sum = 0.12;
            for (int i = 0; i < layer.Length; i++)
            {
                var b = layer[i];
                double dx = x - b.X, dy = y - b.Y;
                sum += b.Weight * Math.Exp(-(dx * dx + dy * dy) * b.InvTwoSigmaSq);
            }
            return Math.Clamp(sum, 0.12, 1.9);
        }

        public (double Metals, double Hydrogen, double Rare, double Organics) Sample(double x, double y) =>
            (Eval(metals, x, y), Eval(hydrogen, x, y), Eval(rare, x, y), Eval(organics, x, y));
    }
}
