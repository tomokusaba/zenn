package main

import (
	"context"
	"fmt"
	"log"
	"net/http"
	"net/url"
	"os"
	"strings"

	"github.com/jackc/pgx/v5/pgxpool"
	"go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
	"go.opentelemetry.io/otel"
	"go.opentelemetry.io/otel/exporters/otlp/otlptrace/otlptracegrpc"
	"go.opentelemetry.io/otel/sdk/resource"
	sdktrace "go.opentelemetry.io/otel/sdk/trace"
	semconv "go.opentelemetry.io/otel/semconv/v1.26.0"
)

func main() {
	ctx := context.Background()
	exporter, err := otlptracegrpc.New(ctx, otlptracegrpc.WithInsecure())
	if err != nil { log.Fatal(err) }
	tp := sdktrace.NewTracerProvider(
		sdktrace.WithBatcher(exporter),
		sdktrace.WithResource(resource.NewWithAttributes(
			semconv.SchemaURL,
			semconv.ServiceName("go"),
		)),
	)
	otel.SetTracerProvider(tp)
	defer func() { _ = tp.Shutdown(ctx) }()

	pool, err := pgxpool.New(ctx, postgresURI(os.Getenv("ConnectionStrings__benchmarkdb")))
	if err != nil { log.Fatal(err) }
	defer pool.Close()

	mux := http.NewServeMux()
	mux.HandleFunc("/", func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path != "/" { http.NotFound(w, r); return }
		_, _ = fmt.Fprint(w, "Hello World!")
	})
	mux.HandleFunc("/health", func(w http.ResponseWriter, _ *http.Request) { _, _ = fmt.Fprint(w, "ok") })
	mux.HandleFunc("/db-read", func(w http.ResponseWriter, r *http.Request) {
		var result string
		if err := pool.QueryRow(r.Context(), "SELECT 'Hello World!'::text").Scan(&result); err != nil {
			http.Error(w, err.Error(), http.StatusInternalServerError)
			return
		}

		_, _ = fmt.Fprint(w, result)
	})
	log.Fatal(http.ListenAndServe(":8080", otelhttp.NewHandler(mux, "go-http")))
}

func postgresURI(value string) string {
	if strings.HasPrefix(value, "postgres://") || strings.HasPrefix(value, "postgresql://") {
		return value
	}
	settings := map[string]string{}
	for _, item := range strings.Split(value, ";") {
		key, setting, found := strings.Cut(item, "=")
		if found { settings[key] = setting }
	}
	user := url.UserPassword(settings["Username"], settings["Password"])
	return (&url.URL{
		Scheme: "postgresql",
		User: user,
		Host: settings["Host"] + ":" + settings["Port"],
		Path: "/" + settings["Database"],
	}).String()
}
