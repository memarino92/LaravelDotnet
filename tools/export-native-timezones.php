<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,512,JSON_THROW_ON_ERROR);
if (timezone_version_get()!==$manifest['dependencies']['timelib']['timezoneVersion']) throw new \RuntimeException('Reference timezone version differs from the pinned catalog.');
class NativeTimezoneCases extends FilePresenceCases
{
    protected function convert($value) {
        if ($value instanceof Stringable) return ['$stringable'=>(string)$value];
        if ($value instanceof \stdClass) return ['$object'=>true];
        return parent::convert($value);
    }
}
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$declarations='';
preg_match_all('/    public function (testValidateTimezone[^ (]*)\(\)/',$source,$names);$methods=$names[1];
if (count($methods)!==15) throw new \RuntimeException('Expected all fifteen original timezone methods.');
foreach ($methods as $method) {
    if (!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeTimezone extends NativeTimezoneCases {'.$declarations.'}');
$cases=new ReplayNativeTimezone;$cases->includeErrorKeys=true;$cases->messageRules=['timezone','string','required'];
foreach ($methods as $method) {$cases->method=$method;$cases->$method();} $originalCount=count($cases->rows);
$path=$argv[1].'/timezone-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'UTC',null,UPLOAD_ERR_OK,true);
$cases->method='nativeTimezoneTypesAndGuards';
$states=[[],[null],[''],[' '],[false],[true],[0],[1],[[]],[['UTC']],[new \stdClass],[$file],[new Stringable('UTC')],['UTC'],['utc'],['GMT'],['Europe/Kyiv'],['Europe/Kiev'],['America/New_York'],['Asia/Kolkata']];
foreach ($states as $state) foreach (['timezone','timezone:','timezone:all_with_bc','timezone:Europe','timezone:per_country,ua','nullable|timezone','sometimes|timezone','bail|timezone|string'] as $rule) {
    $input=[];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$rule);
}
$cases->method='nativeTimezoneWildcardMessages';
$cases->scenario(['rows'=>[['zone'=>'Europe/Kyiv'],['zone'=>'Europe/London'],['zone'=>$file]]],['rows.*.zone'=>'timezone:per_country,ua'],['rows.*.zone'=>'Timezone :position'],['timezone'=>':attribute must use a Ukrainian timezone.']);
$catalog=[];
foreach (['ALL','ALL_WITH_BC','AFRICA','AMERICA','ANTARCTICA','ARCTIC','ASIA','ATLANTIC','AUSTRALIA','EUROPE','INDIAN','PACIFIC','UTC'] as $group)
    $catalog[]=['rule'=>'timezone:'.$group,'identifiers'=>timezone_identifiers_list(constant(\DateTimeZone::class.'::'.$group))];
$countries=[];
foreach (timezone_identifiers_list() as $id) { $location=(new \DateTimeZone($id))->getLocation(); if ($location!==false && $location['country_code']!=='??') $countries[$location['country_code']]=true; }
$countries['ZZ']=true;ksort($countries);
foreach (array_keys($countries) as $country) $catalog[]=['rule'=>'timezone:per_country,'.strtolower($country),'identifiers'=>timezone_identifiers_list(\DateTimeZone::PER_COUNTRY,$country)];
file_put_contents($argv[2],json_encode(['timezoneVersion'=>timezone_version_get(),'originalCount'=>$originalCount,'cases'=>$cases->rows,'catalog'=>$catalog],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
