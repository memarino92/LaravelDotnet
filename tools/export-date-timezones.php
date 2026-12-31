<?php
require $argv[3];
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
if (PHP_VERSION !== '8.4.29' || timezone_version_get() !== $manifest['dependencies']['timelib']['timezoneVersion']) throw new RuntimeException('Date transitions require the pinned PHP/tzdb runtime.');
$start=(new DateTimeImmutable('0001-01-01T00:00:00Z'))->getTimestamp();
$end=(new DateTimeImmutable('2500-01-01T00:00:00Z'))->getTimestamp();
$zones=[];
foreach (DateTimeZone::listIdentifiers(DateTimeZone::ALL_WITH_BC) as $name) {
    $zone=new DateTimeZone($name); $transitions=$zone->getTransitions($start,$end);
    if ($transitions===false) $transitions=[['ts'=>$start,'offset'=>$zone->getOffset(new DateTimeImmutable('@'.$start))]];
    $zones[$name]=array_map(fn($row)=>[$row['ts'],$row['offset']],$transitions);
}
file_put_contents($argv[2],json_encode(['version'=>timezone_version_get(),'zones'=>$zones],JSON_THROW_ON_ERROR|JSON_UNESCAPED_SLASHES)."\n");
