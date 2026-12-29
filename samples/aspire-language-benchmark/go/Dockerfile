FROM golang:1.27.5-bookworm AS build
WORKDIR /src
COPY go.mod go.sum ./
RUN go mod download
COPY main.go .
RUN CGO_ENABLED=0 go build -trimpath -o /benchmark .

FROM gcr.io/distroless/static-debian12:nonroot
COPY --from=build /benchmark /benchmark
EXPOSE 8080
ENTRYPOINT ["/benchmark"]
