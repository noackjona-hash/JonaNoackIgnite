package main

import (
	"bytes"
	"embed"
	"encoding/base64"
	"encoding/json"
	"flag"
	"fmt"
	"image"
	"image/jpeg"
	"image/png"
	"io"
	"log"
	"net"
	"net/http"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strconv"
	"time"
)

//go:embed web/index.html
var webFS embed.FS

type analyzeResponse struct {
	Metrics    Metrics `json:"metrics"`
	ThermalB64 string  `json:"thermal"`
	HotspotB64 string  `json:"hotspot"`
	CompareB64 string  `json:"compare"`
	OrigMidB64 string  `json:"orig_mid"`
}

func main() {
	irPath := flag.String("ir", "", "Optional: Einzelbild testen und PNGs speichern (ohne Browser)")
	outDir := flag.String("out", ".", "Ausgabeordner für -ir")
	addr := flag.String("addr", "127.0.0.1:0", "Lokale Server-Adresse")
	noBrowser := flag.Bool("no-browser", false, "Browser nicht automatisch öffnen")
	bench := flag.Int("bench", 0, "Optional: N Durchläufe auf -ir messen")
	flag.Parse()

	if *irPath != "" {
		ti, err := LoadThermalFile(*irPath)
		if err != nil {
			log.Fatalf("Fehler beim Laden: %v", err)
		}
		p := Params{Schwelle: 18, Zaun: 2.5, Mitte: 0.5, Grenze: 2.2}
		t0 := time.Now()
		res := Analyze(ti, p)
		ms := float64(time.Since(t0).Microseconds()) / 1000.0
		if *bench > 0 {
			tb := time.Now()
			for i := 0; i < *bench; i++ {
				res = Analyze(ti, p)
			}
			ms = float64(time.Since(tb).Microseconds()) / 1000.0 / float64(*bench)
		}
		if err := os.MkdirAll(*outDir, 0o755); err != nil {
			log.Fatalf("Ordner-Fehler: %v", err)
		}
		savePNG(filepath.Join(*outDir, "go_thermal.png"), res.Thermal)
		savePNG(filepath.Join(*outDir, "go_hotspot.png"), res.Hotspot)
		savePNG(filepath.Join(*outDir, "go_compare.png"), res.Compare)
		savePNG(filepath.Join(*outDir, "go_orig_mid.png"), res.OrigMid)
		m := res.Metrics
		fmt.Printf("OK | %dx%d | Celsius=%v (%.1f-%.1f) | Adern=%d | Hotspots=%d | L=%.1f R=%.1f MaxDiff=%.1f Warn=%v | %.2f ms (%.0f FPS)\n",
			m.Width, m.Height, m.Celsius, m.TMin, m.TMax, m.Adern, m.Hotspots, m.AvgL, m.AvgR, m.DiffMax, m.Warn, ms, 1000.0/ms)
		return
	}

	mux := http.NewServeMux()
	mux.HandleFunc("/", serveIndex)
	mux.HandleFunc("/api/analyze", handleAnalyze)

	ln, err := net.Listen("tcp", *addr)
	if err != nil {
		log.Fatalf("Port-Fehler: %v", err)
	}
	url := "http://" + ln.Addr().String()
	fmt.Printf("IGNITE Live läuft lokal unter %s (Beenden mit Strg+C)\n", url)
	if !*noBrowser {
		openBrowser(url)
	}
	log.Fatal(http.Serve(ln, mux))
}

func serveIndex(w http.ResponseWriter, r *http.Request) {
	data, err := webFS.ReadFile("web/index.html")
	if err != nil {
		http.Error(w, "UI fehlt", http.StatusInternalServerError)
		return
	}
	w.Header().Set("Content-Type", "text/html; charset=utf-8")
	_, _ = w.Write(data)
}

func handleAnalyze(w http.ResponseWriter, r *http.Request) {
	if r.Method != http.MethodPost {
		http.Error(w, "Nur POST erlaubt", http.StatusMethodNotAllowed)
		return
	}
	data, err := io.ReadAll(io.LimitReader(r.Body, 20<<20))
	if err != nil || len(data) == 0 {
		http.Error(w, "Leeres Bild", http.StatusBadRequest)
		return
	}
	q := r.URL.Query()
	p := Params{
		Schwelle: parseFloat(q.Get("schwelle"), 18),
		Zaun:     parseFloat(q.Get("zaun"), 2.5),
		Mitte:    parseFloat(q.Get("mitte"), 0.5),
		Grenze:   parseFloat(q.Get("grenze"), 2.2),
	}
	maxW := 420
	if q.Get("live") == "0" {
		maxW = 640
	}

	t0 := time.Now()
	ti, err := DecodeThermalBytes(data, maxW)
	if err != nil {
		http.Error(w, "Bild nicht lesbar: "+err.Error(), http.StatusBadRequest)
		return
	}
	res := Analyze(ti, p)
	ms := float64(time.Since(t0).Microseconds()) / 1000.0
	res.Metrics.ElapsedMs = ms
	if ms > 0 {
		res.Metrics.FPS = 1000.0 / ms
	}

	resp := analyzeResponse{
		Metrics:    res.Metrics,
		ThermalB64: encodeJPEGB64(res.Thermal, 82),
		HotspotB64: encodeJPEGB64(res.Hotspot, 85),
		CompareB64: encodeJPEGB64(res.Compare, 85),
		OrigMidB64: encodeJPEGB64(res.OrigMid, 82),
	}
	w.Header().Set("Content-Type", "application/json")
	_ = json.NewEncoder(w).Encode(resp)
}

func encodeJPEGB64(img *image.RGBA, quality int) string {
	var buf bytes.Buffer
	_ = jpeg.Encode(&buf, img, &jpeg.Options{Quality: quality})
	return "data:image/jpeg;base64," + base64.StdEncoding.EncodeToString(buf.Bytes())
}

func savePNG(path string, img *image.RGBA) {
	f, err := os.Create(path)
	if err != nil {
		log.Fatalf("Speicherfehler %s: %v", path, err)
	}
	defer f.Close()
	if err := png.Encode(f, img); err != nil {
		log.Fatalf("PNG-Fehler %s: %v", path, err)
	}
}

func parseFloat(s string, def float64) float64 {
	if s == "" {
		return def
	}
	v, err := strconv.ParseFloat(s, 64)
	if err != nil {
		return def
	}
	return v
}

func openBrowser(url string) {
	switch runtime.GOOS {
	case "windows":
		_ = exec.Command("rundll32", "url.dll,FileProtocolHandler", url).Start()
	case "darwin":
		_ = exec.Command("open", url).Start()
	default:
		_ = exec.Command("xdg-open", url).Start()
	}
}
