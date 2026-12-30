<?php

namespace LaravelDotnetReference;

use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use Symfony\Component\HttpFoundation\File\File;
use Symfony\Component\HttpFoundation\File\UploadedFile;

class FilePresenceCases
{
    public string $method = '';
    public array $rows = [], $messages = [];
    public array $counts = [];
    public array $messageRules = ['required','present','filled','missing','prohibited','file'];
    public bool $includeErrorKeys = false;
    public function getIlluminateArrayTranslator() { return new Translator(new ArrayLoader,'en'); }
    public function assertTrue($actual) { $this->record($actual,true); }
    public function assertFalse($actual) { $this->record($actual,false); }
    public function assertCount($expected,$actual) {
        if (count($actual)!==$expected) throw new \RuntimeException('Pinned presence count failed in '.$this->method);
        $this->counts[]=['source'=>$this->method,'count'=>$expected];
    }
    public function assertSame($expected,$actual) {
        if ($expected !== $actual) throw new \RuntimeException('Pinned presence message failed in '.$this->method);
        if (is_array($expected)) {
            $v=RecordingValidator::$last; $valid=$v->passes(); $this->record($valid,$valid);
            return;
        }
        $this->messages[] = ['source'=>$this->method,'message'=>$actual];
    }
    public function matrix(array $input,string $rule): void {
        $v = new RecordingValidator($this->getIlluminateArrayTranslator(),$input,['upload'=>$rule]);
        $actual=$v->passes(); $this->record($actual,$actual);
    }
    public function scenario(array $input,array $rules,array $attributes,array $messages,array $values=[]): void {
        $v=new RecordingValidator($this->getIlluminateArrayTranslator(),$input,$rules,$messages,$attributes);
        if (count($values)) $v->setValueNames($values);
        $actual=$v->passes(); $this->record($actual,$actual);
        // Preserve the existing scenario field order after capturing constructor options.
        unset($this->rows[array_key_last($this->rows)]['attributes'],$this->rows[array_key_last($this->rows)]['customMessages']);
        $this->rows[array_key_last($this->rows)]['attributes']=$attributes;
        $this->rows[array_key_last($this->rows)]['customMessages']=$messages;
        if (count($values)) $this->rows[array_key_last($this->rows)]['values']=$values;
    }
    public function exceptionMatrix(array $input,string $rule,string $class): void {
        $v=new RecordingValidator($this->getIlluminateArrayTranslator(),$input,['upload'=>$rule]);
        try { $v->passes(); }
        catch (\Throwable $error) {
            if (!$error instanceof $class) throw $error;
            $this->rows[]=['source'=>$this->method,'input'=>$this->convert($input),'rules'=>['upload'=>$rule],
                'exception'=>['class'=>get_class($error),'message'=>$error->getMessage()]];
            return;
        }
        throw new \RuntimeException('Expected parameter exception for '.$rule);
    }
    protected function convert($value) {
        if (is_float($value)) return ['$float'=>$value];
        if ($value instanceof File) return $value->getPath() === '' ? ['$emptyPathFile'=>true] : ['$file'=>true,'name'=>$value instanceof UploadedFile ? $value->getClientOriginalName() : 'reference.txt','length'=>$value instanceof UploadedFile ? $value->getSize() : 1];
        if ($value instanceof \Countable && !is_array($value)) return ['$countable'=>count($value)];
        return is_array($value) ? array_map(fn($item)=>$this->convert($item),$value) : $value;
    }
    private function record(bool $actual,bool $expected): void {
        if ($actual !== $expected) throw new \RuntimeException('Pinned presence assertion failed in '.$this->method);
        $v=RecordingValidator::$last;
        $templates=[];
        foreach ($this->messageRules as $rule) $templates[$rule]=$v->getTranslator()->get('validation.'.$rule);
        $this->rows[]=['source'=>$this->method,'input'=>$this->convert($v->originalData),'rules'=>$v->originalRules,
            'valid'=>$v->messages()->count()===0,'messages'=>$v->messages()->all(),'templates'=>$templates];
        if ($this->includeErrorKeys) $this->rows[array_key_last($this->rows)]['errorMap']=$v->messages()->getMessages();
        if (count($v->originalAttributes)) $this->rows[array_key_last($this->rows)]['attributes']=$v->originalAttributes;
        if (count($v->originalMessages)) $this->rows[array_key_last($this->rows)]['customMessages']=$v->originalMessages;
    }
}
