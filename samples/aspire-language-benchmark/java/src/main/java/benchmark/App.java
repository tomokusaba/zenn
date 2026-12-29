package benchmark;

import com.zaxxer.hikari.HikariConfig;
import com.zaxxer.hikari.HikariDataSource;
import com.sun.net.httpserver.HttpExchange;
import com.sun.net.httpserver.HttpServer;
import io.opentelemetry.api.OpenTelemetry;
import io.opentelemetry.api.common.AttributeKey;
import io.opentelemetry.api.trace.Span;
import io.opentelemetry.exporter.otlp.trace.OtlpGrpcSpanExporter;
import io.opentelemetry.sdk.OpenTelemetrySdk;
import io.opentelemetry.sdk.resources.Resource;
import io.opentelemetry.sdk.trace.SdkTracerProvider;
import io.opentelemetry.sdk.trace.export.BatchSpanProcessor;
import java.net.InetSocketAddress;
import java.nio.charset.StandardCharsets;
import javax.sql.DataSource;
import java.util.concurrent.Executors;

public final class App {
  public static void main(String[] args) throws Exception {
    String endpoint = System.getenv().getOrDefault("OTEL_EXPORTER_OTLP_ENDPOINT", "http://localhost:4317");
    var exporterBuilder = OtlpGrpcSpanExporter.builder().setEndpoint(endpoint);
    String configuredHeaders = System.getenv("OTEL_EXPORTER_OTLP_HEADERS");
    if (configuredHeaders != null) {
      for (String header : configuredHeaders.split(",")) {
        int separator = header.indexOf('=');
        if (separator > 0) exporterBuilder.addHeader(header.substring(0, separator), header.substring(separator + 1));
      }
    }
    var provider = SdkTracerProvider.builder()
        .addSpanProcessor(BatchSpanProcessor.builder(exporterBuilder.build()).build())
        .setResource(Resource.getDefault().toBuilder().put(AttributeKey.stringKey("service.name"), "java").build())
        .build();
    OpenTelemetry openTelemetry = OpenTelemetrySdk.builder().setTracerProvider(provider).build();
    var tracer = openTelemetry.getTracer("benchmark");
    var database = databasePool(System.getenv("ConnectionStrings__benchmarkdb"));
    var server = HttpServer.create(new InetSocketAddress(8080), 0);
    server.setExecutor(Executors.newFixedThreadPool(8));
    server.createContext("/", exchange -> handle(exchange, tracer, database));
    server.start();
    Runtime.getRuntime().addShutdownHook(new Thread(() -> {
      database.close();
      provider.close();
    }));
  }

  private static void handle(HttpExchange exchange, io.opentelemetry.api.trace.Tracer tracer, DataSource database) {
    Span span = tracer.spanBuilder(exchange.getRequestMethod() + " " + exchange.getRequestURI().getPath()).startSpan();
    try {
      if ("/".equals(exchange.getRequestURI().getPath())) reply(exchange, "Hello World!");
      else if ("/health".equals(exchange.getRequestURI().getPath())) reply(exchange, "ok");
      else if ("/db-read".equals(exchange.getRequestURI().getPath())) {
        try (var connection = database.getConnection();
             var statement = connection.createStatement();
             var result = statement.executeQuery("SELECT 'Hello World!'::text")) {
          result.next();
          reply(exchange, result.getString(1));
        } catch (Exception error) {
          error.printStackTrace();
          reply(exchange, "db error", 500);
        }
      } else reply(exchange, "not found", 404);
    } finally { span.end(); }
  }

  private static String jdbcUrl(String connectionString) {
    if (connectionString.startsWith("postgres://") || connectionString.startsWith("postgresql://")) {
      var uri = java.net.URI.create(connectionString);
      String query = uri.getRawUserInfo() == null ? "" : "?user=" + uri.getRawUserInfo().replace(":", "&password=");
      return "jdbc:postgresql://" + uri.getHost() + ":" + uri.getPort() + uri.getPath() + query;
    }
    var settings = new java.util.HashMap<String, String>();
    for (String item : connectionString.split(";")) {
      int separator = item.indexOf('=');
      if (separator > 0) settings.put(item.substring(0, separator), item.substring(separator + 1));
    }
    return "jdbc:postgresql://" + settings.get("Host") + ":" + settings.getOrDefault("Port", "5432")
        + "/" + settings.get("Database") + "?user=" + settings.get("Username")
        + "&password=" + java.net.URLEncoder.encode(settings.get("Password"), StandardCharsets.UTF_8);
  }

  private static HikariDataSource databasePool(String connectionString) {
    var config = new HikariConfig();
    config.setJdbcUrl(jdbcUrl(connectionString));
    config.setMaximumPoolSize(8);
    return new HikariDataSource(config);
  }

  private static void reply(HttpExchange exchange, String body) { reply(exchange, body, 200); }
  private static void reply(HttpExchange exchange, String body, int status) {
    try {
      byte[] bytes = body.getBytes(StandardCharsets.UTF_8);
      exchange.getResponseHeaders().set("Content-Type", "text/plain; charset=utf-8");
      exchange.sendResponseHeaders(status, bytes.length);
      exchange.getResponseBody().write(bytes);
      exchange.close();
    } catch (Exception error) { exchange.close(); }
  }
}
