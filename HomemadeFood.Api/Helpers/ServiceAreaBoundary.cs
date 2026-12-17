using System.Text.Json;

namespace HomemadeFood.Api.Helpers;

// A bounded simple polygon is sufficient for the first regional pilot. Reject
// holes, self-intersections and antimeridian crossings rather than guessing.
public sealed class ServiceAreaBoundary
{
    private const double Epsilon = 1e-10;
    private readonly Point[] points;
    private readonly record struct Point(double X, double Y);
    private ServiceAreaBoundary(Point[] points) => this.points = points;
    public static ServiceAreaBoundary Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            var root = doc.RootElement;
            if (root.GetProperty("type").GetString() != "Polygon") throw Invalid();
            var rings = root.GetProperty("coordinates");
            if (rings.GetArrayLength() != 1) throw Invalid();
            var ring = rings[0];
            if (ring.GetArrayLength() is < 4 or > 201) throw Invalid();
            var points = ring.EnumerateArray().Select(p =>
            {
                if (p.GetArrayLength() != 2) throw Invalid();
                var x = p[0].GetDouble(); var y = p[1].GetDouble();
                if (!double.IsFinite(x) || !double.IsFinite(y) || Math.Abs(x) > 180 || Math.Abs(y) > 90) throw Invalid();
                return new Point(x, y);
            }).ToArray();
            if (points[0] != points[^1] || points.Max(p => p.X) - points.Min(p => p.X) > 180) throw Invalid();
            if (points[..^1].Distinct().Count() != points.Length - 1) throw Invalid();
            double area = 0;
            for (var i = 0; i < points.Length - 1; i++)
            {
                area += points[i].X * points[i + 1].Y - points[i + 1].X * points[i].Y;
                if (i > 0 && Math.Abs(Cross(points[i - 1], points[i], points[i + 1])) < Epsilon) throw Invalid();
                for (var j = i + 2; j < points.Length - 1; j++)
                {
                    if (i == 0 && j == points.Length - 2) continue;
                    if (Intersects(points[i], points[i + 1], points[j], points[j + 1])) throw Invalid();
                }
            }
            if (Math.Abs(area) < Epsilon || Math.Abs(Cross(points[^2], points[0], points[1])) < Epsilon) throw Invalid();
            return new ServiceAreaBoundary(points);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
        { throw Invalid(); }
    }
    public bool Contains(double latitude, double longitude)
    {
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || Math.Abs(latitude) > 90 || Math.Abs(longitude) > 180) return false;
        var point = new Point(longitude, latitude); var inside = false;
        for (var i = 0; i < points.Length - 1; i++)
        {
            var a = points[i]; var b = points[i + 1];
            if (OnSegment(a, b, point)) return true;
            if ((a.Y > point.Y) != (b.Y > point.Y) && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }
    private static double Cross(Point a, Point b, Point p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
    private static bool OnSegment(Point a, Point b, Point p) => Math.Abs(Cross(a, b, p)) < Epsilon && p.X >= Math.Min(a.X, b.X) - Epsilon && p.X <= Math.Max(a.X, b.X) + Epsilon && p.Y >= Math.Min(a.Y, b.Y) - Epsilon && p.Y <= Math.Max(a.Y, b.Y) + Epsilon;
    private static bool Intersects(Point a, Point b, Point c, Point d)
    {
        var abC = Cross(a, b, c); var abD = Cross(a, b, d); var cdA = Cross(c, d, a); var cdB = Cross(c, d, b);
        return (abC * abD < 0 && cdA * cdB < 0) || OnSegment(a, b, c) || OnSegment(a, b, d) || OnSegment(c, d, a) || OnSegment(c, d, b);
    }
    private static ArgumentException Invalid() => new("Bölge sınırı 3–200 köşeli, kapalı, kesişmeyen ve deliksiz bir GeoJSON Polygon olmalıdır; koordinat sırası boylam, enlemdir.");
}
