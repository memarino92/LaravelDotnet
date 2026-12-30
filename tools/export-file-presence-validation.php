<?php

namespace LaravelDotnetReference;

use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use Symfony\Component\HttpFoundation\File\File;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';

require __DIR__.'/reference-validation/file-presence.php';

$methods=['testValidateFilled','testValidatePresent','testValidateMissing','testProhibited'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php'); $body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use Countable; use Symfony\Component\HttpFoundation\File\File; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayFilePresenceCases extends FilePresenceCases {'.$body.'}');
$cases=new ReplayFilePresenceCases;
foreach ($methods as $method) { $cases->method=$method; $cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/presence-upload.txt'; file_put_contents($path,'');
$empty=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$unnamed=new UploadedFile($path,'',null,UPLOAD_ERR_OK,true);
$other=$argv[1].'/presence-nonempty.txt'; file_put_contents($other,'x');
$nonempty=new UploadedFile($other,'file.txt',null,UPLOAD_ERR_OK,true);
$values=[null,'',' ',"\0\t\v", "\u{00a0}",[],['x'=>null],[null],false,true,0,'0',1,$empty,$unnamed,$nonempty];
$rules=['present','filled','missing','prohibited','present|file','filled|file','missing|file','prohibited|file',
    'nullable|present|file','nullable|filled|file','nullable|missing|file','nullable|prohibited|file',
    'bail|present|file','bail|filled|file','bail|missing|file','bail|prohibited|file',
    'file|present','file|filled','file|missing','file|prohibited',
    'sometimes|present|file','sometimes|filled|file','sometimes|missing|file','sometimes|prohibited|file',
    'missing|prohibited|filled|present|file','prohibited|required|file'];
$cases->method='nativeFilePresenceMatrix';
foreach ($values as $value) foreach ($rules as $rule) $cases->matrix(['upload'=>$value],$rule);
foreach ($rules as $rule) $cases->matrix([],$rule);
$cases->method='explicitAndWildcardPresenceOrder';
$cases->scenario(['uploads'=>[[],['file'=>$empty]],'profile.photo'=>$empty],['uploads.*.file'=>'present|file','profile\\.photo'=>'prohibited'],
    ['uploads.*.file'=>'Upload :position'],['present'=>':attribute must exist.','prohibited'=>'The :attribute field is prohibited.']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages,
    'adaptations'=>['The constructed Symfony empty-path File is represented by a null upload; IFormFile denotes an actual upload, including selected zero-byte files.']],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
