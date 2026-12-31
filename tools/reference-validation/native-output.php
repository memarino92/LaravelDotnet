<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;

class NativeValidatedCases extends FilePresenceCases
{
    public function getIlluminateArrayTranslator() {
        $loader=new \Illuminate\Translation\ArrayLoader;
        $loader->addMessages('en','validation',require $GLOBALS['argv'][1].'/validation.php');
        return new \Illuminate\Translation\Translator($loader,'en');
    }
    public function assertEquals($expected,$actual) {
        if($expected!=$actual)throw new \RuntimeException('Pinned validated assertion failed in '.$this->method);
        $v=RecordingValidator::$last;
        $this->rows[]=['source'=>$this->method,'input'=>$this->convert($v->originalData),'rules'=>$v->originalRules,'expected'=>$this->convert($actual),'prune'=>$v->excludeUnvalidatedArrayKeys];
    }
    protected function convert($value) {
        if($value instanceof Stringable)return ['$stringable'=>(string)$value];
        if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\\TH:i:s.uP')];
        if(is_float($value)&&!is_finite($value))return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        return parent::convert($value);
    }
    public function output(array $input,array $rules,bool $prune) {
        $copy=function($value)use(&$copy){return is_array($value)?array_map($copy,$value):(is_object($value)?clone $value:$value);};
        $input=$copy($input);
        $v=new RecordingValidator($this->getIlluminateArrayTranslator(),$input,$rules);$v->excludeUnvalidatedArrayKeys=$prune;
        try{$actual=$v->validated();$this->assertEquals($actual,$actual);}
        catch(\Illuminate\Validation\ValidationException $error){$this->rows[]=['source'=>$this->method,'input'=>$this->convert($input),'rules'=>$rules,'errors'=>$error->errors(),'prune'=>$prune];}
    }
}
