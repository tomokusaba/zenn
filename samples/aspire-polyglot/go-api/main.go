package main

import (
	"context"
	"encoding/json"
	"errors"
	"log/slog"
	"net"
	"net/http"
	"os"
	"os/signal"
	"time"

	"github.com/redis/go-redis/v9"
	"go.opentelemetry.io/contrib/bridges/otelslog"
	"go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
	"go.opentelemetry.io/otel"
	"go.opentelemetry.io/otel/attribute"
	"go.opentelemetry.io/otel/metric"
)

var (
	tracer = otel.Tracer("aspire-polyglot.go-api")
	meter  = otel.Meter("aspire-polyglot.go-api")
	logger = otelslog.NewLogger("aspire-polyglot.go-api")
)

func main() {
	if err := run(); err != nil {
		slog.New(slog.NewJSONHandler(os.Stdout, nil)).Error("application failed", "error", err)
		os.Exit(1)
	}
}

func run() error {
	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt)
	defer stop()

	shutdown, err := setupOTelSDK(ctx)
	if err != nil {
		return err
	}
	defer func() {
		_ = shutdown(context.Background())
	}()

	redisOptions, err := redisOptionsFromEnvironment(os.Getenv)
	if err != nil {
		return err
	}
	redisClient := redis.NewClient(redisOptions)
	defer redisClient.Close()

	handler, err := newHTTPHandler(redisClient)
	if err != nil {
		return err
	}

	port := os.Getenv("PORT")
	if port == "" {
		port = "8080"
	}
	server := &http.Server{
		Addr:         net.JoinHostPort("0.0.0.0", port),
		BaseContext:  func(net.Listener) context.Context { return ctx },
		Handler:      handler,
		ReadTimeout:  5 * time.Second,
		WriteTimeout: 10 * time.Second,
	}

	serverError := make(chan error, 1)
	go func() {
		logger.Info("go API listening", "port", port)
		serverError <- server.ListenAndServe()
	}()

	select {
	case err = <-serverError:
		return errors.Join(err, http.ErrServerClosed)
	case <-ctx.Done():
		stop()
		return server.Shutdown(context.Background())
	}
}

func newHTTPHandler(redisClient redis.UniversalClient) (http.Handler, error) {
	requests, err := meter.Int64Counter(
		"go.work.requests",
		metric.WithDescription("Number of Redis-backed Go work requests."),
	)
	if err != nil {
		return nil, err
	}

	mux := http.NewServeMux()
	mux.HandleFunc("GET /health", func(response http.ResponseWriter, _ *http.Request) {
		writeJSON(response, http.StatusOK, map[string]string{"status": "ok"})
	})
	mux.HandleFunc("GET /work/{key}", func(response http.ResponseWriter, request *http.Request) {
		ctx, span := tracer.Start(request.Context(), "go.redis.increment")
		defer span.End()

		key := request.PathValue("key")
		span.SetAttributes(attribute.Int("work.key.length", len(key)))
		visits, operationError := redisClient.Incr(ctx, "go:"+key).Result()
		if operationError != nil {
			span.RecordError(operationError)
			logger.ErrorContext(ctx, "Redis increment failed", "error", operationError)
			writeJSON(response, http.StatusBadGateway, map[string]string{"error": "redis unavailable"})
			return
		}

		requests.Add(ctx, 1)
		logger.InfoContext(ctx, "Go work completed", "keyLength", len(key), "visits", visits)
		writeJSON(response, http.StatusOK, map[string]any{"key": key, "visits": visits})
	})

	return otelhttp.NewHandler(mux, "go-api"), nil
}

func writeJSON(response http.ResponseWriter, status int, value any) {
	response.Header().Set("Content-Type", "application/json")
	response.WriteHeader(status)
	_ = json.NewEncoder(response).Encode(value)
}
