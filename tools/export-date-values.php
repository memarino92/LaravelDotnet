<?php
namespace LaravelDotnetReference;
$uriDateReplay=true; $uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
if (\Composer\InstalledVersions::getReference('nesbot/carbon') !== $manifest['dependencies']['carbon']['commit']) throw new \RuntimeException('Installed Carbon differs from pin.');
foreach ([\Carbon\Traits\Creator::class=>'src/Carbon/Traits/Creator.php',\Carbon\CarbonTimeZone::class=>'src/Carbon/CarbonTimeZone.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== $manifest['dependencies']['carbon']['files'][$file]) throw new \RuntimeException('Installed Carbon date source differs from pin.');
if (hash_file('sha256',(new \ReflectionClass(\Illuminate\Support\Stringable::class))->getFileName()) !== hash_file('sha256',$argv[1].'/Stringable.php')) throw new \RuntimeException('Installed fluent date source differs from pin.');
date_default_timezone_set('UTC');
$now='2020-02-29T12:34:56.000000+00:00';
\Illuminate\Support\Carbon::setTestNow($now);
$dateCalls=[];
class ObservedDateString extends \Illuminate\Support\Stringable {
    public function toDate($format=null,$tz=null) {
        $call=['input'=>base64_encode((string)$this),'format'=>$format,'timezone'=>native($tz)];
        try {
            $result=parent::toDate($format,$tz); $GLOBALS['dateCalls'][]=[...$call,'result'=>native($result)]; return $result;
        } catch (\Throwable $error) { $GLOBALS['dateCalls'][]=[...$call,'error'=>get_class($error),'message'=>base64_encode($error->getMessage())]; throw $error; }
    }
}
$source=str_replace('use Illuminate\\Support\\Stringable;', 'use LaravelDotnetReference\\ObservedDateString as Stringable;',file_get_contents($argv[1].'/SupportStringableTest.php'));
file_put_contents($argv[1].'/ReplayDateStringTest.php',$source); require $argv[1].'/ReplayDateStringTest.php';
$cases=[]; $methods=['testToDate','testToDateThrowsException','test_date_method'];
foreach ($methods as $method) {
    $dateCalls=[]; $events=[]; $expectedDateException=null;
    try {
        if ($method==='test_date_method') (new \Illuminate\Tests\Support\SupportUriTest)->$method();
        else (new \Illuminate\Tests\Support\SupportStringableTest)->$method();
        if ($expectedDateException) throw new \RuntimeException('Expected fluent date exception was not thrown.');
    } catch (\Throwable $error) { if (!$expectedDateException || !$error instanceof $expectedDateException) throw $error; }
    $cases[]=['source'=>$method,'stringCalls'=>$dateCalls,'uriEvents'=>$events];
}
$inputs=['2020-01-01 12:30:00 est','2020-01-01 12:30:00 gmt',"2020-01-01\0invalid",'01-02-03','70-01-01','next week','last week','this week','first day of next month','last day of this month','last day of February 2020','tomorrow noon','yesterday 15:30','2020-01-01 +1 day','+1 month -1 day','2 hours 30 minutes','2020-03-08 02:30:00','2020-11-01 01:30:00','2020-10-25 02:30:00','2020-03-29 02:30:00','2020-01-01 12:00:00 UTC','2020-01-01 12:00:00 EST','2020-01-01 12:00:00 America/New_York','','now','today','tomorrow','yesterday','noon','midnight','20-01-01 16:30:25','2020-01-01','16:30:25','2020-02-30','2020-13-01','2020-01-01T12:34:56.123456+03:30','@1577896225','next monday','+1 month','1 day ago','not a date',"\xff"];
foreach ($inputs as $input) foreach ([null,'UTC','America/Santiago','America/New_York','Asia/Kathmandu','Europe/Berlin'] as $zone) {
    $dateCalls=[]; try { (new ObservedDateString($input))->toDate(null,$zone); } catch (\Throwable) {}
    $cases[]=['source'=>'date-parse','stringCalls'=>$dateCalls,'uriEvents'=>[]];
}
foreach ([['1577896225','U'],['2020-01-01','Y-m-d'],['2020-01-01','!Y-m-d'],['16:30','H:i'],['2020-01-01 16:30:25','Y-m-d H:i:s'],['2020-02-30','Y-m-d'],['not a date','Y-m-d'],['2020-01-01','invalid_format'],['2020-01-01','Y-m-d|'],['2020','Y'],['12','m'],['29','d'],['2020 02','Y! m'],['2020 02','Y m|'],['2020-01-01 12:30:59.123456','!Y-m-d H:i:s.u'],['2020-01-01 +0530','Y-m-d O'],['2020-01-01 America/New_York','Y-m-d e'],['2020-01-01 EST','Y-m-d T'],['February 29, 2020','F j, Y'],['',''],['2020-01-01T12:30:00+05:30','c'],['pm 3','a g'],['3 pm','g a'],['2020-01-01 +0500 !','Y-m-d O !'],['2020-01-01 +0500 UTC','Y-m-d O T'],['2020  01   02','Y m d'],['2020-01-01 trailing','Y-m-d+']] as [$input,$format]) foreach ([null,'UTC','America/Santiago'] as $zone) {
    $dateCalls=[]; try { (new ObservedDateString($input))->toDate($format,$zone); } catch (\Throwable) {}
    $cases[]=['source'=>'date-format','stringCalls'=>$dateCalls,'uriEvents'=>[]];
}
foreach (['UTC','America/New_York','America/Santiago','Asia/Kathmandu','Europe/Berlin','Pacific/Apia'] as $zone) foreach (['1970-01-01 12:00:00','2050-06-01 12:00:00','2499-12-31 12:00:00','2500-01-01 12:00:00','2999-07-01 12:00:00'] as $input) {
    $dateCalls=[]; try { (new ObservedDateString($input))->toDate(null,$zone); } catch (\Throwable) {}
    $cases[]=['source'=>'date-history','stringCalls'=>$dateCalls,'uriEvents'=>[]];
}
foreach (['Invalid/Zone','+05:30','-0330','EST',0,5,-5,'5.75',false,true] as $zone) {
    $dateCalls=[]; try { (new ObservedDateString('2020-01-01 12:00:00'))->toDate(null,$zone); } catch (\Throwable) {}
    $cases[]=['source'=>'date-timezone','stringCalls'=>$dateCalls,'uriEvents'=>[]];
}
foreach (range(0,255) as $byte) {
    $dateCalls=[]; try { (new ObservedDateString('2020-01-01'.chr($byte)))->toDate(); } catch (\Throwable) {}
    $cases[]=['source'=>'date-bytes','stringCalls'=>$dateCalls,'uriEvents'=>[]];
}
foreach (["\u{0085}","\u{00a0}","\u{2003}","\u{2028}","\u{202f}","\u{3000}"] as $space) foreach ([$space.'2020-01-01','2020-01-01'.$space,'2020-01-01'.$space.'12:30:00'] as $input) {
    $dateCalls=[]; try { (new ObservedDateString($input))->toDate(); } catch (\Throwable) {}
    $cases[]=['source'=>'date-whitespace','stringCalls'=>$dateCalls,'uriEvents'=>[]];
}
foreach (['e','T','O','P','p'] as $token) foreach (['UTC','utc','Z','z','+0530','+05:30','GMT+0530','EST','est','America/New_York'] as $zoneText) {
    $dateCalls=[]; try { (new ObservedDateString('2020-01-01 '.$zoneText))->toDate('Y-m-d '.$token); } catch (\Throwable) {}
    $cases[]=['source'=>'date-format-timezone','stringCalls'=>$dateCalls,'uriEvents'=>[]];
}
$fractionalNow='2020-02-29T12:34:56.123456+00:00'; \Illuminate\Support\Carbon::setTestNow($fractionalNow);
foreach ([['',''],['now',null],['1577896225','U'],['1577896225.654321','U.u'],['2020-01-01','Y-m-d'],['16:30','H:i'],['2020-01-01','!Y-m-d'],['2020-01-01','Y-m-d|'],['1577896225','U|']] as [$input,$format]) {
    $dateCalls=[]; try { (new ObservedDateString($input))->toDate($format); } catch (\Throwable) {}
    $cases[]=['source'=>'date-microseconds','now'=>$fractionalNow,'stringCalls'=>$dateCalls,'uriEvents'=>[]];
}
\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['now'=>$now,'originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
