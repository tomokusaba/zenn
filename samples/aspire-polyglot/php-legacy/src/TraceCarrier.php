<?php

declare(strict_types=1);

final class TraceCarrier
{
    /**
     * @param array<string, mixed> $server
     * @return array<string, string>
     */
    public static function fromServer(array $server): array
    {
        $carrier = [];
        foreach ($server as $key => $value) {
            if (!is_string($key) || !is_string($value)) {
                continue;
            }
            if (!str_starts_with($key, 'HTTP_')) {
                continue;
            }

            $carrier[strtolower(str_replace('_', '-', substr($key, 5)))] = $value;
        }

        return $carrier;
    }
}
