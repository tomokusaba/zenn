<?php

declare(strict_types=1);

use PHPUnit\Framework\TestCase;

final class TraceCarrierTest extends TestCase
{
    public function testTraceparentIsConvertedToOpenTelemetryCarrier(): void
    {
        $carrier = TraceCarrier::fromServer([
            'HTTP_TRACEPARENT' => '00-abc-def-01',
            'HTTP_X_REQUEST_ID' => 'request-1',
            'REQUEST_METHOD' => 'GET',
        ]);

        self::assertSame('00-abc-def-01', $carrier['traceparent']);
        self::assertSame('request-1', $carrier['x-request-id']);
        self::assertArrayNotHasKey('request-method', $carrier);
    }
}
