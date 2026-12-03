package main

import (
	"crypto/tls"
	"errors"
	"net"
	"os"
	"strings"

	"github.com/redis/go-redis/v9"
)

func redisOptionsFromEnvironment(getenv func(string) string) (*redis.Options, error) {
	if connectionString := getenv("ConnectionStrings__redis"); connectionString != "" {
		return redisOptionsFromConnectionString(connectionString)
	}

	passwordFile := getenv("REDIS_PASSWORD_FILE")
	if passwordFile == "" {
		return nil, errors.New("REDIS_PASSWORD_FILE is required in Compose mode")
	}
	password, err := os.ReadFile(passwordFile)
	if err != nil {
		return nil, err
	}

	host := getenv("REDIS_HOST")
	if host == "" {
		host = "redis"
	}
	port := getenv("REDIS_PORT")
	if port == "" {
		port = "6379"
	}
	return &redis.Options{
		Addr:     net.JoinHostPort(host, port),
		Password: strings.TrimSpace(string(password)),
	}, nil
}

func redisOptionsFromConnectionString(value string) (*redis.Options, error) {
	if strings.HasPrefix(value, "redis://") || strings.HasPrefix(value, "rediss://") {
		return redis.ParseURL(value)
	}

	parts := strings.Split(value, ",")
	options := &redis.Options{}
	for index, part := range parts {
		key, rawValue, found := strings.Cut(strings.TrimSpace(part), "=")
		if !found {
			if index == 0 && rawValue == "" {
				options.Addr = key
				continue
			}
			return nil, errors.New("invalid Redis connection string item")
		}

		switch strings.ToLower(key) {
		case "host":
			options.Addr = rawValue
		case "port":
			if options.Addr == "" {
				options.Addr = "localhost"
			}
			options.Addr += ":" + rawValue
		case "password":
			options.Password = rawValue
		case "ssl", "tls":
			if strings.EqualFold(rawValue, "true") {
				options.TLSConfig = &tls.Config{MinVersion: tls.VersionTLS12}
			}
		}
	}

	if options.Addr == "" {
		return nil, errors.New("Redis connection string does not contain an address")
	}
	return options, nil
}
