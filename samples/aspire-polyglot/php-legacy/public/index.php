<?php

declare(strict_types=1);

use OpenTelemetry\API\Globals;
use OpenTelemetry\API\Trace\Propagation\TraceContextPropagator;
use OpenTelemetry\API\Trace\SpanKind;

require dirname(__DIR__) . '/vendor/autoload.php';

header('Content-Type: application/json');

$method = $_SERVER['REQUEST_METHOD'] ?? 'GET';
$path = parse_url($_SERVER['REQUEST_URI'] ?? '/', PHP_URL_PATH) ?: '/';

if ($method === 'GET' && $path === '/health') {
    echo json_encode(['status' => 'ok'], JSON_THROW_ON_ERROR);
    return;
}

if ($method !== 'GET' || !preg_match('#^/legacy/([^/]+)$#', $path, $matches)) {
    http_response_code(404);
    echo json_encode(['error' => 'not found'], JSON_THROW_ON_ERROR);
    return;
}

$parent = TraceContextPropagator::getInstance()->extract(
    TraceCarrier::fromServer($_SERVER),
);
$tracer = Globals::tracerProvider()->getTracer('aspire-polyglot.php-legacy');
$span = $tracer
    ->spanBuilder('GET /legacy/{key}')
    ->setParent($parent)
    ->setSpanKind(SpanKind::KIND_SERVER)
    ->startSpan();
$scope = $span->activate();

try {
    $key = rawurldecode($matches[1]);
    $span->setAttribute('http.request.method', $method);
    $span->setAttribute('url.path', $path);
    $span->setAttribute('legacy.key.length', strlen($key));
    $traceId = $span->getContext()->getTraceId();

    Globals::meterProvider()
        ->getMeter('aspire-polyglot.php-legacy')
        ->createCounter('php.legacy.requests')
        ->add(1);

    error_log(sprintf(
        'legacy request completed keyLength=%d traceId=%s',
        strlen($key),
        $traceId,
    ));
    echo json_encode(
        [
            'key' => $key,
            'legacy' => true,
            'traceId' => $traceId,
        ],
        JSON_THROW_ON_ERROR,
    );
} finally {
    $span->end();
    $scope->detach();
}
