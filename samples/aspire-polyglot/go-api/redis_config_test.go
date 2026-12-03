package main

import (
	"os"
	"path/filepath"
	"testing"
)

func TestRedisOptionsFromStackExchangeStyleConnectionString(t *testing.T) {
	options, err := redisOptionsFromConnectionString(
		"localhost:6380,password=secret,ssl=true",
	)
	if err != nil {
		t.Fatal(err)
	}
	if options.Addr != "localhost:6380" {
		t.Fatalf("unexpected address: %s", options.Addr)
	}
	if options.Password != "secret" {
		t.Fatal("password was not parsed")
	}
	if options.TLSConfig == nil {
		t.Fatal("TLS was not enabled")
	}
}

func TestRedisOptionsRejectsMissingAddress(t *testing.T) {
	_, err := redisOptionsFromConnectionString("password=secret")
	if err == nil {
		t.Fatal("expected an error")
	}
}

func TestRedisOptionsFromComposeSecret(t *testing.T) {
	passwordFile := filepath.Join(t.TempDir(), "redis-password")
	if err := os.WriteFile(passwordFile, []byte("compose-secret\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	environment := map[string]string{
		"REDIS_HOST":          "redis",
		"REDIS_PORT":          "6379",
		"REDIS_PASSWORD_FILE": passwordFile,
	}

	options, err := redisOptionsFromEnvironment(func(key string) string {
		return environment[key]
	})
	if err != nil {
		t.Fatal(err)
	}
	if options.Addr != "redis:6379" {
		t.Fatalf("unexpected address: %s", options.Addr)
	}
	if options.Password != "compose-secret" {
		t.Fatal("password file was not read")
	}
}
