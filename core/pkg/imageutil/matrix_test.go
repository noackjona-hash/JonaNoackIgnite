package imageutil

import "testing"

func TestGrayAndFloatMatrixOperations(t *testing.T) {
	g := NewGrayMatrix(4, 3)
	if g.Width != 4 || g.Height != 3 || len(g.Data) != 12 {
		t.Fatalf("unexpected GrayMatrix dimensions: %dx%d len=%d", g.Width, g.Height, len(g.Data))
	}

	g.Set(2, 1, 187)
	g.Set(-1, 0, 99) // out-of-bounds must be a no-op
	g.Set(4, 2, 99)
	if got := g.At(2, 1); got != 187 {
		t.Fatalf("expected 187 at (2,1), got %d", got)
	}
	if got := g.At(-1, 0); got != 0 {
		t.Fatalf("expected 0 out-of-bounds, got %d", got)
	}

	cp := g.Clone()
	cp.Set(2, 1, 10)
	if g.At(2, 1) != 187 {
		t.Fatalf("Clone mutated source matrix")
	}

	f := NewFloatMatrix(3, 2)
	if f.Width != 3 || f.Height != 2 || len(f.Data) != 6 {
		t.Fatalf("unexpected FloatMatrix dimensions: %dx%d len=%d", f.Width, f.Height, len(f.Data))
	}
}

func TestSubMatrixExtractionAndClamping(t *testing.T) {
	g := NewGrayMatrix(6, 5)
	for y := 0; y < 5; y++ {
		for x := 0; x < 6; x++ {
			g.Set(x, y, uint8(y*10+x))
		}
	}

	sub := g.SubMatrix(-2, 1, 4, 10) // clamps to [0, 1, 4, 5)
	if sub.Width != 4 || sub.Height != 4 {
		t.Fatalf("expected clamped SubMatrix 4x4, got %dx%d", sub.Width, sub.Height)
	}
	if sub.At(0, 0) != g.At(0, 1) || sub.At(3, 3) != g.At(3, 4) {
		t.Fatalf("SubMatrix values mismatched source")
	}

	degenerate := g.SubMatrix(4, 2, 4, 2)
	if degenerate.Width != 1 || degenerate.Height != 1 {
		t.Fatalf("expected 1x1 fallback for degenerate bounds, got %dx%d", degenerate.Width, degenerate.Height)
	}
}
