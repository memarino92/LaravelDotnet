<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,512,JSON_THROW_ON_ERROR);
foreach(['symfony/uid'=>'uid','ramsey/uuid'=>'ramsey-uuid'] as $package=>$dependency)
    if(\Composer\InstalledVersions::getReference($package)!==$manifest['dependencies'][$dependency]['commit'])throw new \RuntimeException('Installed identifier dependency differs from the pin: '.$package);
class NativeIdentifierCases extends FilePresenceCases
{
    public function assertSame($expected,$actual) {
        if(is_bool($expected)){if($expected)parent::assertTrue($actual);else parent::assertFalse($actual);}else parent::assertSame($expected,$actual);
    }
    protected function convert($value) {
        if($value instanceof Stringable)return ['$stringable'=>(string)$value];
        return parent::convert($value);
    }
}
$plain=['testValidateIp','testValidateMacAddress','testValidateHexColor','testValidateHexColorDoesNotThrowOnNonStringValue','testValidateWithValidUlid','testValidateWithInvalidUlid'];
$providers=['testValidateWithValidUuid'=>'validUuidList','testValidateWithInvalidUuid'=>'invalidUuidList','testValidateWithUuidWithVersionConstraint'=>'uuidVersionList'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$body='';
foreach(array_merge($plain,array_keys($providers),array_values($providers)) as $method){
    if (!preg_match('/    public (?:static )?function '.$method.'\([^)]*\)(?:\s*:\s*void)?\s*\{.*?(?=\n    (?:public|protected) (?:static )?function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeIdentifiers extends NativeIdentifierCases {'.$body.'}');
$names=['ip','ipv4','ipv6','mac_address','hex_color','uuid','ulid'];
$cases=new ReplayNativeIdentifiers;$cases->includeErrorKeys=true;$cases->messageRules=array_merge($cases->messageRules,$names);
foreach($plain as $method){$cases->method=$method;$cases->$method();}
foreach($providers as $method=>$provider){$cases->method=$method;foreach(ReplayNativeIdentifiers::$provider() as $arguments)$cases->$method(...$arguments);}
$originalCount=count($cases->rows);
$path=$argv[1].'/identifier-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[false],[true],[123],[1.25],[[]],[['x']],[$file],['127.0.0.1'],['127.1'],['127.00.0.1'],['0x7f000001'],
    ['::1'],['::ffff:192.0.2.1'],['::ffff:192.000.2.1'],['fe80::1%1'],['[::1]'],['2001:db8:0:0:0:0:0:1'],['2001:db8::1 '],
    ['01:23:45:67:89:ab'],['01-23-45-67-89-ab'],['0123.4567.89ab'],['0123456789ab'],['01:23-45:67:89:ab'],
    ['#fff'],["#fff\n"],['#ffff'],['#ffffff'],['#ffffffff'],['fff'],['#12345'],
    ['a0a2a2d2-0b87-4a18-83f2-2529882be2de'],['00000000-0000-0000-0000-000000000000'],['FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF'],
    ['01gd6r360bp37zj17nxb55yv40'],['81gd6r360bp37zj17nxb55yv40'],[new Stringable('127.0.0.1')],[new Stringable('01:23:45:67:89:ab')],
    [new Stringable('#fff')],[new Stringable('a0a2a2d2-0b87-4a18-83f2-2529882be2de')]];
$cases->method='nativeIdentifierTypes';
foreach($states as $state)foreach($names as $rule){$data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$rule);}
$cases->method='identifierGuards';
foreach([[],[null],[''],[$file]] as $state)foreach($names as $rule)foreach(['nullable|','sometimes|','bail|'] as $prefix){
    $data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$prefix.$rule.'|file');
}
$cases->method='nativeUuidParameters';
foreach(['00000000-0000-0000-0000-000000000000','FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF','a0a2a2d2-0b87-4a18-83f2-2529882be2de',
    'urn:uuid:a0a2a2d2-0b87-4a18-83f2-2529882be2de','{a0a2a2d2-0b87-4a18-83f2-2529882be2de}','a0a2a2d20b874a1883f22529882be2de'] as $value)
    foreach(['','0','4','max','MAX','foo','4suffix','4.9','4294967296','4,ignored'] as $parameter)$cases->matrix(['upload'=>$value],'uuid:'.$parameter);
$cases->method='identifierWildcardMessages';
foreach($names as $name)$cases->scenario(['rows'=>[['value'=>'bad'],['value'=>$file]]],['rows.*.value'=>$name],
    ['rows.*.value'=>'Value :position'],[$name=>':attribute failed '.$name.'.']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
